namespace AI.Enterprise.Toolbox;

// Server-created context; never accept tool permissions from model arguments.
public sealed record ToolContext(string Mode, string Channel, bool UseMcpTools = true);
