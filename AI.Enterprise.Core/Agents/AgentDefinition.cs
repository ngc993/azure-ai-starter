namespace AI.Enterprise.Core;

public sealed record AgentDefinition(
    string Id,
    string Name,
    string Description,
    string SystemPrompt,
    string DeploymentName,
    string Kind,
    bool Enabled,
    bool UseGreetingMiddleware,
    bool UseMcpTools,
    string Icon = "bot",
    string Mode = ConversationMode.Work,
    string Access = "all",
    string[]? AllowedGroupIds = null);

