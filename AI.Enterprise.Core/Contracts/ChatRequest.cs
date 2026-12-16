namespace AI.Enterprise.Core;

public sealed record ChatRequest(string? Message, string? ConversationId, string? Mode, string? AgentId = null, string[]? AttachmentIds = null);
public sealed record CreateConversationRequest(string? Title, string? Mode);
