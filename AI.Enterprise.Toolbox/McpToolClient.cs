using Azure.Core;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AI.Enterprise.Toolbox;

internal sealed class McpToolClient(IHttpClientFactory httpClients, TokenCredential credential)
{
    public const string HttpClientName = "tool-execution";

    public static Uri ResolveEndpoint(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new InvalidOperationException("The MCP endpoint is not configured correctly.");
        // Accept an existing /mcp URL and legacy base URLs without creating /mcp/mcp.
        return new Uri(endpoint.AbsoluteUri.TrimEnd('/').EndsWith("/mcp", StringComparison.Ordinal)
            ? endpoint.AbsoluteUri.TrimEnd('/') : endpoint.AbsoluteUri.TrimEnd('/') + "/mcp");
    }

    public async Task<CallToolResult> CallAsync(Uri endpoint, string remoteName, IReadOnlyDictionary<string, object?> arguments,
        string? scope, string? features, Func<McpClient, CancellationToken, Task>? validate, CancellationToken cancellationToken)
    {
        Dictionary<string, string>? headers = null;
        if (scope is not null)
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext([scope]), cancellationToken);
            headers = new() { ["Authorization"] = $"Bearer {token.Token}", ["Foundry-Features"] = features! };
        }
        using var http = httpClients.CreateClient(HttpClientName);
        // A fresh session per invocation prevents sharing authenticated MCP state across users/tenants.
        // Connections are still pooled by IHttpClientFactory. No application-level invocation retries.
        await using var transport = new HttpClientTransport(new()
        {
            Endpoint = endpoint,
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = headers
        }, http, loggerFactory: null, ownsHttpClient: false);
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        if (validate is not null) await validate(client, cancellationToken);
        return await client.CallToolAsync(remoteName, arguments, cancellationToken: cancellationToken);
    }
}
