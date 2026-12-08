namespace AI.Enterprise.Core;

public sealed record ChatRequest(string? Message, string? ConversationId, string? Mode);
public sealed record CreateConversationRequest(string? Title, string? Mode);
