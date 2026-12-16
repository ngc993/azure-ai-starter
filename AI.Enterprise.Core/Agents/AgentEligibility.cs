namespace AI.Enterprise.Core;

public static class AgentEligibility
{
    public static bool IsEligible(AgentDefinition agent, string? mode, IReadOnlySet<Guid> groups) =>
        ConversationMode.IsValid(mode) && agent.Enabled && agent.Kind == "specialist" && agent.Mode == mode && AgentAccess.IsAllowed(agent, groups);
}
