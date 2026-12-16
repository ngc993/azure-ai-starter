namespace AI.Enterprise.Core;

public interface IMessageMetadataRepository
{
    Task SaveAsync(string conversationId, string messageId, MessageMetadata metadata, CancellationToken cancellationToken);
    Task<Dictionary<string, MessageMetadata>> ListAsync(string conversationId, CancellationToken cancellationToken);
    Task DeleteAsync(string conversationId, CancellationToken cancellationToken);
}
