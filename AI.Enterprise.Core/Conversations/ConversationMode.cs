namespace AI.Enterprise.Core;

public static class ConversationMode
{
    public const string Work = "work";
    public const string Personal = "personal";

    public static bool IsValid(string? mode) => mode is Work or Personal;
}
