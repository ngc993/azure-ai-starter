using System.Text.Json;
using AI.Enterprise.Core;
using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Agents;

internal sealed class AgentRepository(NpgsqlDataSource dataSource) : IAgentRepository
{
    public async Task<IReadOnlyList<AgentDefinition>> ListAsync(string environment, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var definitions = await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT definition::text FROM agent_definitions WHERE environment = @environment ORDER BY id",
            new { environment }, cancellationToken: cancellationToken));
        return definitions.Select(Parse).ToArray();
    }

    public async Task<StoredAgent?> GetAsync(string environment, string id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AgentRow>(new CommandDefinition(
            "SELECT definition::text AS \"Definition\", version AS \"Version\" FROM agent_definitions WHERE environment = @environment AND id = @id",
            new { environment, id }, cancellationToken: cancellationToken));
        return row is null ? null : new(Parse(row.Definition), row.Version);
    }

    public async Task<bool> UpdateAsync(string environment, AgentDefinition definition, long expectedVersion, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE agent_definitions SET definition = CAST(@Json AS jsonb), version = version + 1
            WHERE environment = @environment AND id = @Id AND version = @expectedVersion
            """, new { environment, definition.Id, Json = JsonSerializer.Serialize(definition), expectedVersion }, cancellationToken: cancellationToken)) == 1;
    }

    private static AgentDefinition Parse(string json) => JsonSerializer.Deserialize<AgentDefinition>(json)
        ?? throw new InvalidOperationException("An agent definition is invalid.");

    private sealed class AgentRow
    {
        public string Definition { get; set; } = "";
        public long Version { get; set; }
    }
}
