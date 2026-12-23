using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;

namespace AI.Enterprise.Toolbox;

internal sealed class FoundryToolProvider(McpToolClient mcp, IConfiguration configuration) : IDisposable
{
    private readonly SemaphoreSlim metadataGate = new(1, 1);
    // At most one allowlisted metadata entry per tool; never cache results, tokens or MCP sessions.
    private readonly Dictionary<string, MetadataEntry> metadata = new(StringComparer.Ordinal);

    public async Task<ToolResult> ExecuteAsync(ToolDefinition definition, ToolContext context,
        IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        var developmentMcp = configuration.GetValue<bool>("Toolbox:UseDevelopmentMcp");
        var isMcp = definition.Provider == ToolProvider.Mcp;
        if (isMcp && (!developmentMcp || !definition.AllowDevelopmentTunnel || definition.RequiresApproval))
            throw new UnauthorizedAccessException("This tool cannot use a development tunnel.");
        var prefix = isMcp && context.Mode == "work" ? "WORK_TOOLBOX_DEV" :
            developmentMcp ? "PERSONAL_TOOLBOX_DEV" : "PERSONAL_TOOLBOX";
        var scope = configuration[$"{prefix}_AUTHORIZATIONSCOPE"];
        var features = configuration[$"{prefix}_FOUNDRYFEATURES"];
        if (!Uri.TryCreate(configuration[$"{prefix}_URI"], UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Fragment) || string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(features))
            throw new InvalidOperationException("The Foundry toolbox is not configured correctly.");

        var remoteName = isMcp ? $"{context.Mode}___{definition.RemoteName}" : definition.RemoteName;
        Uri? expectedServer = null;
        if (isMcp && (!Uri.TryCreate(configuration[context.Mode == "work" ? "Toolbox:WorkMcpEndpoint" : "Toolbox:PersonalMcpEndpoint"],
            UriKind.Absolute, out expectedServer) || expectedServer.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(expectedServer.UserInfo) || !string.IsNullOrEmpty(expectedServer.Query) || !string.IsNullOrEmpty(expectedServer.Fragment)))
            throw new UnauthorizedAccessException("The development MCP endpoint must be a valid HTTPS URL.");
        var values = arguments.ToDictionary(pair =>
            definition.ArgumentNames is { } names && names.TryGetValue(pair.Key, out var remoteKey) ? remoteKey : pair.Key,
            pair => pair.Value, StringComparer.Ordinal);
        var cacheKey = $"{endpoint}|{scope}|{features}|{remoteName}|{expectedServer}";

        var result = await mcp.CallAsync(endpoint, remoteName, values, scope, features, async (client, ct) =>
        {
            var tool = await GetMetadataAsync(client, definition.Name, remoteName, cacheKey, isMcp, ct);
            ValidateApproval(tool, isMcp, expectedServer);
        }, cancellationToken);
        return ToolResult.FromMcp(result);
    }

    private async Task<JsonElement> GetMetadataAsync(McpClient client, string name, string remoteName,
        string cacheKey, bool isMcp, CancellationToken cancellationToken)
    {
        await metadataGate.WaitAsync(cancellationToken);
        try
        {
            if (!isMcp && metadata.TryGetValue(name, out var cached) && cached.Key == cacheKey && cached.Expires > DateTimeOffset.UtcNow)
                return cached.Tool;
            var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
            var tool = tools.SingleOrDefault(tool => tool.Name == remoteName)
                ?? throw new InvalidOperationException("The requested Foundry tool is unavailable.");
            var value = JsonSerializer.SerializeToElement(tool.ProtocolTool);
            // Optional MCP approval and endpoint metadata must be fresh for every invocation.
            var seconds = isMcp ? 0 : configuration.GetValue("Tools:MetadataCacheSeconds", 30);
            if (seconds is < 0 or > 300) throw new InvalidOperationException("Metadata cache duration must be between 0 and 300 seconds.");
            if (metadata.Count >= 32) metadata.Clear();
            if (seconds > 0) metadata[name] = new(cacheKey, value, DateTimeOffset.UtcNow.AddSeconds(seconds));
            return value;
        }
        finally { metadataGate.Release(); }
    }

    private static void ValidateApproval(JsonElement tool, bool isMcp, Uri? expectedServer)
    {
        JsonElement settings = default;
        JsonElement approval = default;
        var hasPolicy = tool.TryGetProperty("_meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
            meta.TryGetProperty("tool_configuration", out settings) && settings.ValueKind == JsonValueKind.Object &&
            settings.TryGetProperty("require_approval", out approval);
        if ((isMcp && !hasPolicy) || (hasPolicy && (approval.ValueKind != JsonValueKind.String || approval.GetString() != "never")))
            throw new UnauthorizedAccessException("This Foundry tool requires an approval workflow.");
        if (isMcp && (!settings.TryGetProperty("server_url", out var server) || server.ValueKind != JsonValueKind.String ||
            !Uri.TryCreate(server.GetString(), UriKind.Absolute, out var actualServer) || actualServer != expectedServer))
            throw new UnauthorizedAccessException("The Foundry MCP endpoint does not match the configured development tunnel.");
    }

    private sealed record MetadataEntry(string Key, JsonElement Tool, DateTimeOffset Expires);

    public void Dispose() => metadataGate.Dispose();
}
