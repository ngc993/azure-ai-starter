using System.ComponentModel;
using AI.Enterprise.Core;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AI.Enterprise.Agents.Tools;

internal sealed class McpTools(IConfiguration configuration, string mode)
{
    [Description("Get the current date and time in UTC.")]
    public Task<string> GetUtcTimeAsync(CancellationToken cancellationToken) => CallAsync("work", "get_utc_time", cancellationToken);

    [Description("Get a general daily wellbeing tip from the personal MCP server.")]
    public Task<string> GetDailyWellbeingTipAsync(CancellationToken cancellationToken) => CallAsync("personal", "get_daily_wellbeing_tip", cancellationToken);

    private async Task<string> CallAsync(string requiredMode, string toolName, CancellationToken cancellationToken)
    {
        if (mode != requiredMode || !ToolPolicy.IsAllowed(mode, toolName)) throw new InvalidOperationException("The tool is not available in this mode.");
        var endpoint = configuration[mode == "work" ? "WORK_MCP_URL" : "PERSONAL_MCP_URL"]
            ?? throw new InvalidOperationException("The MCP endpoint is not configured.");
        var transport = new HttpClientTransport(new() { Endpoint = new Uri($"{endpoint.TrimEnd('/')}/mcp") });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        var result = await client.CallToolAsync(toolName, cancellationToken: cancellationToken);
        if (result.IsError is true) throw new InvalidOperationException("The MCP tool call failed.");
        return result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text
            ?? throw new InvalidOperationException("The MCP response is empty.");
    }
}
