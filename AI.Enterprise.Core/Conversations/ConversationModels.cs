namespace AI.Enterprise.Core;

public sealed record ConversationSummary(string Id, string Title, long CreatedAt);
public sealed record ConversationMessage(string Id, string Role, string Text, MessageMetadata? Metadata = null);
