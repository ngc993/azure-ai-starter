using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace AI.Enterprise.Toolbox;

public sealed record ToolResult(bool Succeeded, string Outcome, string Output)
{
    internal static ToolResult FromMcp(CallToolResult result) => result.IsError is true
        ? Failure("provider_error")
        : new(true, "success", JsonSerializer.Serialize(result));

    // Keep the entire MCP envelope, including structuredContent, annotations and citations.
    // Provider error content may contain private details and is never returned to the model.
    internal static ToolResult Failure(string outcome) => new(false, outcome, "The requested tool is unavailable.");
}
