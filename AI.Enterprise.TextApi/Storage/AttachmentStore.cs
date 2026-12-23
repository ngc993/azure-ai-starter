using System.Security.Cryptography;
using System.Text;
using AI.Enterprise.Core;
using Azure.Storage.Blobs;

namespace AI.Enterprise.TextApi;

public sealed class AttachmentStore(BlobServiceClient blobs, IAttachmentRepository repository)
{
    private readonly BlobContainerClient container = blobs.GetBlobContainerClient("chat-attachments");

    private static string BlobName(string conversationId, Guid id) =>
        $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(conversationId))).ToLowerInvariant()}/{id:N}";

    public async Task<AttachmentInfo> UploadAsync(string conversationId, string mode, string name, byte[] bytes, CancellationToken cancellationToken)
    {
        var (contentType, content) = AttachmentPolicy.Validate(name, bytes);
        var id = Guid.NewGuid();
        var info = new AttachmentInfo(id, name, contentType, content.LongLength);
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blob = container.GetBlobClient(BlobName(conversationId, id));
        await blob.UploadAsync(BinaryData.FromBytes(content), cancellationToken: cancellationToken);
        try
        {
            await repository.AddAsync(new StoredAttachment(info, conversationId, mode, null), cancellationToken);
            return info;
        }
        catch
        {
            await blob.DeleteIfExistsAsync(cancellationToken: CancellationToken.None);
            throw;
        }
    }

    public Task<StoredAttachment?> FindAsync(string conversationId, string mode, Guid id, CancellationToken cancellationToken) =>
        repository.FindAsync(conversationId, mode, id, cancellationToken);

    public async Task<byte[]> ReadAsync(StoredAttachment attachment, CancellationToken cancellationToken)
    {
        var data = await container.GetBlobClient(BlobName(attachment.ConversationId, attachment.Info.Id)).DownloadContentAsync(cancellationToken);
        return data.Value.Content.ToArray();
    }

    public Task BindToMessageAsync(string conversationId, string mode, IReadOnlyList<Guid> ids, string messageId, CancellationToken cancellationToken) =>
        repository.BindToMessageAsync(conversationId, mode, ids, messageId, cancellationToken);

    public async Task<Dictionary<string, List<AttachmentInfo>>> ForConversationAsync(string conversationId, string mode, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, List<AttachmentInfo>>(StringComparer.Ordinal);
        foreach (var attachment in await repository.ListAsync(conversationId, mode, cancellationToken))
        {
            if (attachment.MessageId is not { } messageId) continue;
            if (!result.TryGetValue(messageId, out var list)) result[messageId] = list = [];
            list.Add(attachment.Info);
        }
        return result;
    }

    public async Task<bool> DeleteDraftAsync(StoredAttachment attachment, CancellationToken cancellationToken)
    {
        if (!await repository.DeleteDraftAsync(attachment.ConversationId, attachment.Mode, attachment.Info.Id, cancellationToken)) return false;
        await container.GetBlobClient(BlobName(attachment.ConversationId, attachment.Info.Id)).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        return true;
    }

    public async Task DeleteConversationAsync(string conversationId, string mode, CancellationToken cancellationToken)
    {
        foreach (var attachment in await repository.ListAsync(conversationId, mode, cancellationToken))
            await container.GetBlobClient(BlobName(conversationId, attachment.Info.Id)).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        await repository.DeleteConversationAsync(conversationId, mode, cancellationToken);
    }
}
