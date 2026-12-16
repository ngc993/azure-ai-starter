namespace AI.Enterprise.Core;

public static class AgentConfigurationRules
{
    public const string RouterKind = "router";
    public const string SharedMode = "both";

    public static bool IsModeAllowed(string kind, string? mode) =>
        kind == RouterKind ? mode == SharedMode : ConversationMode.IsValid(mode);

    public static bool IsEnabledRouter(AgentDefinition agent) => agent.Enabled && agent.Kind == RouterKind;
}
