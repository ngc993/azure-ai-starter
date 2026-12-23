using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AI.Enterprise.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AI.Enterprise.Toolbox;

internal sealed class ToolExecutor(ToolRegistry registry, McpToolClient mcp, FoundryToolProvider foundry,
    IConfiguration configuration, ILogger<ToolExecutor> logger) : IToolExecutor
{
    public async Task<ToolResult> ExecuteAsync(string name, string arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var definition = registry.Find(name);
        var usesFoundry = definition?.Provider == ToolProvider.Foundry ||
            string.Equals(configuration["Toolbox:UseDevelopmentMcp"], "true", StringComparison.OrdinalIgnoreCase);
        var provider = definition is null ? "unknown" : usesFoundry ? "foundry" : "mcp";
        var tags = new TagList
        {
            { "tool.name", definition?.Name ?? "unknown" }, { "tool.provider", provider },
            { "tool.mode", ConversationMode.IsValid(context.Mode) ? context.Mode : "unknown" },
            { "tool.channel", context.Channel is "text" or "voice" ? context.Channel : "unknown" }
        };
        using var activity = ToolTelemetry.Source.StartActivity("tool.execute", ActivityKind.Client);
        foreach (var tag in tags) activity?.SetTag(tag.Key, tag.Value);
        var started = Stopwatch.GetTimestamp();
        var result = ToolResult.Failure("error");
        var validatingArguments = true;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (definition is null || !registry.IsAllowed(definition, context) || definition.RequiresApproval)
                return result = ToolResult.Failure("authorization_failure");
            if (Encoding.UTF8.GetByteCount(arguments) > 16384) return result = ToolResult.Failure("invalid_arguments");
            using var json = JsonDocument.Parse(arguments);
            if (!ToolArguments.IsValid(json.RootElement, definition.ArgumentSchema))
                return result = ToolResult.Failure("invalid_arguments");
            validatingArguments = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(definition.Timeout);
            var values = json.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => (object?)property.Value.Clone(), StringComparer.Ordinal);
            if (definition.Provider == ToolProvider.Foundry ||
                configuration.GetValue<bool>("Toolbox:UseDevelopmentMcp"))
                result = await foundry.ExecuteAsync(definition, context, values, timeout.Token);
            else
                result = ToolResult.FromMcp(await mcp.CallAsync(
                    McpToolClient.ResolveEndpoint(configuration[definition.EndpointSetting!]), definition.RemoteName, values,
                    null, null, null, timeout.Token));
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = ToolResult.Failure("cancelled");
            throw;
        }
        catch (OperationCanceledException) { return result = ToolResult.Failure("timeout"); }
        catch (UnauthorizedAccessException) { return result = ToolResult.Failure("authorization_failure"); }
        catch (JsonException) when (validatingArguments) { return result = ToolResult.Failure("invalid_arguments"); }
        catch (Exception exception)
        {
            // Deliberately omit exception messages, arguments, URLs, tokens and provider output.
            logger.LogWarning("Tool {ToolName} failed ({ErrorType}).", definition?.Name ?? "unknown", exception.GetType().Name);
            return result;
        }
        finally
        {
            tags.Add("tool.outcome", result.Outcome);
            activity?.SetTag("tool.outcome", result.Outcome);
            if (!result.Succeeded && result.Outcome != "cancelled") activity?.SetStatus(ActivityStatusCode.Error, result.Outcome);
            ToolTelemetry.Invocations.Add(1, tags);
            ToolTelemetry.Duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
            if (!result.Succeeded && result.Outcome != "cancelled") ToolTelemetry.Errors.Add(1, tags);
            if (result.Outcome == "timeout") ToolTelemetry.Timeouts.Add(1, tags);
            if (result.Outcome == "authorization_failure") ToolTelemetry.AuthorizationFailures.Add(1, tags);
        }
    }
}
