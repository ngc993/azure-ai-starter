namespace AI.Enterprise.Toolbox;

// Server-created context; never accept tool permissions from model arguments.
// A null selection preserves legacy callers and independent Voice configuration.
public sealed record ToolContext(string Mode, string Channel, bool UseMcpTools = true,
    IReadOnlySet<string>? AllowedMcpTools = null);
