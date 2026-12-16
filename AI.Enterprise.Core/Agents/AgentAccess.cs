namespace AI.Enterprise.Core;

public static class AgentAccess
{
    public const string All = "all";
    public const string Groups = "groups";
    public const int MaxGroups = 100;

    public static bool IsValid(string? access, IReadOnlyList<string>? groupIds) => access switch
    {
        All => groupIds is null || groupIds.Count <= MaxGroups && groupIds.All(id => Guid.TryParse(id, out _)),
        Groups => groupIds is { Count: > 0 and <= MaxGroups } && groupIds.All(id => Guid.TryParse(id, out _)),
        _ => false
    };

    public static bool IsAllowed(AgentDefinition agent, IReadOnlySet<Guid> groups) => agent.Access switch
    {
        All => true,
        Groups => IsValid(Groups, agent.AllowedGroupIds) && agent.AllowedGroupIds is not null &&
            agent.AllowedGroupIds.Any(id => Guid.TryParse(id, out var group) && groups.Contains(group)),
        _ => false
    };
}
