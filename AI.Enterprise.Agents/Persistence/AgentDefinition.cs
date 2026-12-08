namespace AI.Enterprise.Agents.Persistence;

public sealed record AgentDefinition(
    string Id,
    string Name,
    string Description,
    string SystemPrompt,
    string DeploymentName,
    string Kind,
    bool Enabled,
    bool UseGreetingMiddleware,
    bool UseMcpTools);

public sealed record UpdateAgentRequest(
    string? Name,
    string? Description,
    string? SystemPrompt,
    string? DeploymentName,
    bool Enabled,
    bool UseGreetingMiddleware,
    bool UseMcpTools);
