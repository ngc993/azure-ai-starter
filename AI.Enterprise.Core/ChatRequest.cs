namespace AI.Enterprise.Core;

public sealed record ChatTurn(string Role, string Text);
public sealed record ChatRequest(string? Message, string? Mode, ChatTurn[]? History);
