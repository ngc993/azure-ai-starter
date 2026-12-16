namespace AI.Enterprise.Core;

public interface IAttachmentRepository
{
    Task AddAsync(StoredAttachment attachment, CancellationToken cancellationToken);
    Task<StoredAttachment?> FindAsync(string conversationId, string mode, Guid id, CancellationToken cancellationToken);
    Task BindToMessageAsync(string conversationId, string mode, IReadOnlyList<Guid> ids, string messageId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StoredAttachment>> ListAsync(string conversationId, string mode, CancellationToken cancellationToken);
    Task<bool> DeleteDraftAsync(string conversationId, string mode, Guid id, CancellationToken cancellationToken);
    Task DeleteConversationAsync(string conversationId, string mode, CancellationToken cancellationToken);
}
