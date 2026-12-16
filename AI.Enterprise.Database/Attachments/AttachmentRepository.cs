using AI.Enterprise.Core;
using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Attachments;

internal sealed class AttachmentRepository(NpgsqlDataSource dataSource) : IAttachmentRepository
{
    private const string Columns = "id AS \"Id\", filename AS \"Name\", content_type AS \"ContentType\", size_bytes AS \"Size\", conversation_id AS \"ConversationId\", mode AS \"Mode\", message_id AS \"MessageId\"";

    public async Task AddAsync(StoredAttachment attachment, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO conversation_attachments (id, conversation_id, mode, filename, content_type, size_bytes)
            VALUES (@Id, @ConversationId, @Mode, @Name, @ContentType, @Size)
            """, new { attachment.Info.Id, attachment.ConversationId, attachment.Mode, attachment.Info.Name, attachment.Info.ContentType, attachment.Info.Size }, cancellationToken: cancellationToken));
    }

    public async Task<StoredAttachment?> FindAsync(string conversationId, string mode, Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AttachmentRow>(new CommandDefinition(
            $"SELECT {Columns} FROM conversation_attachments WHERE conversation_id = @conversationId AND mode = @mode AND id = @id",
            new { conversationId, mode, id }, cancellationToken: cancellationToken));
        return row?.ToModel();
    }

    public async Task BindToMessageAsync(string conversationId, string mode, IReadOnlyList<Guid> ids, string messageId, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return;
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("Attachment IDs must be unique.", nameof(ids));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE conversation_attachments SET message_id = @messageId
            WHERE conversation_id = @conversationId AND mode = @mode AND id = ANY(@Ids) AND message_id IS NULL
            """, new { conversationId, mode, messageId, Ids = ids.ToArray() }, transaction, cancellationToken: cancellationToken));
        if (updated != ids.Count) throw new InvalidOperationException("Attachments are no longer available.");
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StoredAttachment>> ListAsync(string conversationId, string mode, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AttachmentRow>(new CommandDefinition(
            $"SELECT {Columns} FROM conversation_attachments WHERE conversation_id = @conversationId AND mode = @mode ORDER BY created_at, id",
            new { conversationId, mode }, cancellationToken: cancellationToken));
        return rows.Select(row => row.ToModel()).ToArray();
    }

    public async Task<bool> DeleteDraftAsync(string conversationId, string mode, Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM conversation_attachments
            WHERE conversation_id = @conversationId AND mode = @mode AND id = @id AND message_id IS NULL
            """, new { conversationId, mode, id }, cancellationToken: cancellationToken)) == 1;
    }

    public async Task DeleteConversationAsync(string conversationId, string mode, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM conversation_attachments WHERE conversation_id = @conversationId AND mode = @mode",
            new { conversationId, mode }, cancellationToken: cancellationToken));
    }

    private sealed class AttachmentRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string ContentType { get; set; } = "";
        public long Size { get; set; }
        public string ConversationId { get; set; } = "";
        public string Mode { get; set; } = "";
        public string? MessageId { get; set; }
        public StoredAttachment ToModel() => new(new(Id, Name, ContentType, Size), ConversationId, Mode, MessageId);
    }
}
