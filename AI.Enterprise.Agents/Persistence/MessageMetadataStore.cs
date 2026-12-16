using AI.Enterprise.Core;
using Microsoft.Extensions.Logging;

namespace AI.Enterprise.Agents.Persistence;

public sealed class MessageMetadataStore(IMessageMetadataRepository repository, ILogger<MessageMetadataStore> logger)
{
    public async Task SaveAsync(string conversationId, string? messageId, MessageMetadata metadata, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(messageId)) return;
        try { await repository.SaveAsync(conversationId, messageId, metadata, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not save response metadata for conversation {ConversationId}.", conversationId);
        }
    }

    public async Task<Dictionary<string, MessageMetadata>> ListAsync(string conversationId, CancellationToken cancellationToken)
    {
        try { return await repository.ListAsync(conversationId, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not load response metadata for conversation {ConversationId}.", conversationId);
            return new(StringComparer.Ordinal);
        }
    }

    public async Task DeleteAsync(string conversationId, CancellationToken cancellationToken)
    {
        try { await repository.DeleteAsync(conversationId, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not delete response metadata for conversation {ConversationId}.", conversationId);
        }
    }
}
