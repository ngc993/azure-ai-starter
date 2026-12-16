namespace AI.Enterprise.Core;

public sealed record MessageMetadata(string AgentId, string AgentName, string? DeploymentName, IReadOnlyList<ToolInvocation> Tools, string? AgentIcon = null);
