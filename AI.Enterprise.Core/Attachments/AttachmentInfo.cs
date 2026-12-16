namespace AI.Enterprise.Core;

public sealed record AttachmentInfo(Guid Id, string Name, string ContentType, long Size);
public sealed record StoredAttachment(AttachmentInfo Info, string ConversationId, string Mode, string? MessageId);
