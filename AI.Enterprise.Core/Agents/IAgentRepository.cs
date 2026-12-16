namespace AI.Enterprise.Core;

public sealed record StoredAgent(AgentDefinition Definition, long Version);
public sealed class AgentConcurrencyException() : Exception("The agent was changed by another administrator. Reload and try again.");

public interface IAgentRepository
{
    Task<IReadOnlyList<AgentDefinition>> ListAsync(string environment, CancellationToken cancellationToken);
    Task<StoredAgent?> GetAsync(string environment, string id, CancellationToken cancellationToken);
    Task<bool> UpdateAsync(string environment, AgentDefinition definition, long expectedVersion, CancellationToken cancellationToken);
}
