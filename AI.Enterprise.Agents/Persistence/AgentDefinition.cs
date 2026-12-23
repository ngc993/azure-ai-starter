namespace AI.Enterprise.Agents.Persistence;

public sealed record UpdateAgentRequest(
    string? Name,
    string? Description,
    string? SystemPrompt,
    string? DeploymentName,
    bool Enabled,
    bool UseGreetingMiddleware,
    bool UseMcpTools,
    string? Icon = null,
    string? Mode = null,
    string? Access = null,
    string[]? AllowedGroupIds = null,
    string[]? AllowedMcpTools = null);

public static class AgentIcons
{
    public static bool IsValid(string icon) => icon is "bot" or "briefcase" or "code" or "compass" or "globe" or "lightbulb" or "shield" or "sparkles" or "headphones" or "branch";
}
