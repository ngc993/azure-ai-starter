namespace AI.Enterprise.Core;

public sealed record ChatRequest(string? Message, string? ConversationId);
public sealed record CreateConversationRequest(string? Title);
