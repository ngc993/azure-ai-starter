namespace AI.Enterprise.Core;

public static class ToolPolicy
{
    public const string GetUtcTime = "get_utc_time";
    public const string GetDailyWellbeingTip = "get_daily_wellbeing_tip";
    public const string SearchWeb = "search_web";

    public static bool IsAllowed(string? mode, string? tool) => (mode, tool) switch
    {
        (ConversationMode.Work, GetUtcTime) => true,
        (ConversationMode.Personal, GetDailyWellbeingTip or SearchWeb) => true,
        _ => false
    };
}
