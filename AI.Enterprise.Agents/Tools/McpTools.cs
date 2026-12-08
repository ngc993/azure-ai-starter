using System.ComponentModel;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AI.Enterprise.Agents.Tools;

internal sealed class McpTools(IConfiguration configuration)
{
    [Description("Get the current date and time in UTC.")]
    public async Task<string> GetUtcTimeAsync(CancellationToken cancellationToken)
    {
        var endpoint = configuration["MCP_URL"]
            ?? throw new InvalidOperationException("MCP_URL is not configured.");
        var transport = new HttpClientTransport(new() { Endpoint = new Uri($"{endpoint.TrimEnd('/')}/mcp") });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        var result = await client.CallToolAsync("get_utc_time", cancellationToken: cancellationToken);
        if (result.IsError is true) throw new InvalidOperationException("The MCP tool call failed.");
        return result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text
            ?? throw new InvalidOperationException("The MCP response is empty.");
    }
}
