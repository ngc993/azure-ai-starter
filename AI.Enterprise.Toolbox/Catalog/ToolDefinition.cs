using System.Text.Json;

namespace AI.Enterprise.Toolbox;

public enum ToolProvider { Mcp, Foundry }

public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonElement ArgumentSchema,
    ToolProvider Provider,
    IReadOnlySet<string> AllowedModes,
    TimeSpan Timeout,
    bool RequiresApproval,
    string RemoteName,
    string? EndpointSetting = null,
    bool AllowDevelopmentTunnel = false,
    IReadOnlyDictionary<string, string>? ArgumentNames = null);
