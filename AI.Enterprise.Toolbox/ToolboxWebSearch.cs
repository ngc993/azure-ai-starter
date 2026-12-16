using System.Text.Json;
using Azure.Core;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;

namespace AI.Enterprise.Toolbox;

public static class ToolboxWebSearch
{
    public static async Task<string> SearchAsync(IConfiguration configuration, TokenCredential credential, string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 2000)
            throw new ArgumentException("Invalid search query.");

        return await CallAsync(configuration, credential, false, "web_search", new Dictionary<string, object?> { ["search_query"] = query }, cancellationToken);
    }

    public static async Task<string> CallDevelopmentMcpAsync(IConfiguration configuration, TokenCredential credential, bool work, CancellationToken cancellationToken)
    {
        if (!UseDevelopmentMcp(configuration)) throw new InvalidOperationException("Development MCP toolboxes are disabled.");
        var tool = work ? "work___get_utc_time" : "personal___get_daily_wellbeing_tip";
        return await CallAsync(configuration, credential, work, tool, new Dictionary<string, object?>(), cancellationToken);
    }

    public static bool UseDevelopmentMcp(IConfiguration configuration) =>
        string.Equals(configuration["Toolbox:UseDevelopmentMcp"], "true", StringComparison.OrdinalIgnoreCase);

    private static async Task<string> CallAsync(IConfiguration configuration, TokenCredential credential, bool work, string toolName,
        IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        var prefix = work ? "WORK_TOOLBOX_DEV" : UseDevelopmentMcp(configuration) ? "PERSONAL_TOOLBOX_DEV" : "PERSONAL_TOOLBOX";
        var endpoint = configuration[$"{prefix}_URI"];
        var scope = configuration[$"{prefix}_AUTHORIZATIONSCOPE"];
        var features = configuration[$"{prefix}_FOUNDRYFEATURES"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(features))
            throw new InvalidOperationException("The toolbox is not configured.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token = await credential.GetTokenAsync(new TokenRequestContext([scope]), timeout.Token);
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = uri,
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string>
            {
                ["Authorization"] = $"Bearer {token.Token}",
                ["Foundry-Features"] = features
            }
        });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        var tool = tools.SingleOrDefault(item => item.Name == toolName)
            ?? throw new InvalidOperationException("The requested toolbox tool is unavailable.");
        var metadata = JsonSerializer.SerializeToElement(tool.ProtocolTool);
        JsonElement approval = default;
        JsonElement settings = default;
        var hasApprovalPolicy = metadata.TryGetProperty("_meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
            meta.TryGetProperty("tool_configuration", out settings) && settings.ValueKind == JsonValueKind.Object &&
            settings.TryGetProperty("require_approval", out approval);
        if (toolName != "web_search" && !hasApprovalPolicy)
            throw new InvalidOperationException("The toolbox MCP tool has no approval policy.");
        if (hasApprovalPolicy && (approval.ValueKind != JsonValueKind.String || approval.GetString() != "never"))
            throw new InvalidOperationException("This toolbox tool requires an approval workflow.");

        if (toolName != "web_search")
        {
            var endpointSetting = work ? "Toolbox:WorkMcpEndpoint" : "Toolbox:PersonalMcpEndpoint";
            if (!settings.TryGetProperty("server_url", out var configuredServer) || configuredServer.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(configuredServer.GetString(), UriKind.Absolute, out var actualServer) ||
                !Uri.TryCreate(configuration[endpointSetting], UriKind.Absolute, out var expectedServer) ||
                actualServer != expectedServer)
                throw new InvalidOperationException("The toolbox MCP endpoint does not match the current development tunnel.");
        }

        var result = await client.CallToolAsync(toolName, arguments, cancellationToken: timeout.Token);
        if (result.IsError is true) throw new InvalidOperationException("The toolbox tool failed.");
        return JsonSerializer.Serialize(result);
    }
}
