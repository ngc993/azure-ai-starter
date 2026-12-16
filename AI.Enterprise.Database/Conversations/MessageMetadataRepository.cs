using System.Text.Json;
using AI.Enterprise.Core;
using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Conversations;

internal sealed class MessageMetadataRepository(NpgsqlDataSource dataSource) : IMessageMetadataRepository
{
    public async Task SaveAsync(string conversationId, string messageId, MessageMetadata metadata, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO conversation_message_metadata (conversation_id, message_id, agent_id, agent_name, deployment_name, tools, agent_icon)
            VALUES (@conversationId, @messageId, @AgentId, @AgentName, @DeploymentName, CAST(@Tools AS jsonb), @AgentIcon)
            ON CONFLICT (conversation_id, message_id) DO UPDATE SET
                agent_id = EXCLUDED.agent_id, agent_name = EXCLUDED.agent_name, deployment_name = EXCLUDED.deployment_name,
                tools = EXCLUDED.tools, agent_icon = EXCLUDED.agent_icon
            """, new { conversationId, messageId, metadata.AgentId, metadata.AgentName, metadata.DeploymentName, Tools = JsonSerializer.Serialize(metadata.Tools), metadata.AgentIcon }, cancellationToken: cancellationToken));
    }

    public async Task<Dictionary<string, MessageMetadata>> ListAsync(string conversationId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<MetadataRow>(new CommandDefinition("""
            SELECT message_id AS "MessageId", agent_id AS "AgentId", agent_name AS "AgentName",
                deployment_name AS "DeploymentName", tools::text AS "Tools", agent_icon AS "AgentIcon"
            FROM conversation_message_metadata WHERE conversation_id = @conversationId
            """, new { conversationId }, cancellationToken: cancellationToken));
        return rows.ToDictionary(row => row.MessageId, row => new MessageMetadata(row.AgentId, row.AgentName, row.DeploymentName,
            JsonSerializer.Deserialize<List<ToolInvocation>>(row.Tools) ?? [], row.AgentIcon), StringComparer.Ordinal);
    }

    public async Task DeleteAsync(string conversationId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM conversation_message_metadata WHERE conversation_id = @conversationId",
            new { conversationId }, cancellationToken: cancellationToken));
    }

    private sealed class MetadataRow
    {
        public string MessageId { get; set; } = "";
        public string AgentId { get; set; } = "";
        public string AgentName { get; set; } = "";
        public string? DeploymentName { get; set; }
        public string Tools { get; set; } = "[]";
        public string? AgentIcon { get; set; }
    }
}
