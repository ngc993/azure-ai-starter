using AI.Enterprise.Database.Configuration;
using System.ComponentModel;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);
var azureCredential = builder.AddApplicationAzureCredential();
builder.AddNpgsqlDataSource("agentdb");
await builder.AddDatabaseApplicationConfigurationAsync();
builder.AddServiceDefaults();
builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapMcp("/");
app.MapMcp("/mcp");
app.Run();

[McpServerToolType]
public static class PersonalTools
{
    [McpServerTool(Name = "get_daily_wellbeing_tip"), Description("Get a general daily wellbeing tip.")]
    public static string GetDailyWellbeingTip()
    {
        string[] tips =
        [
            "Take a short walk and notice your surroundings.",
            "Make time for a relaxing activity you enjoy.",
            "Stay hydrated throughout the day.",
            "Take a few minutes away from screens.",
            "Reach out to someone you enjoy talking to.",
            "Make room for a regular sleep routine.",
            "Take a few slow breaths when you need a break."
        ];
        return tips[(DateTime.UtcNow.DayOfYear - 1) % tips.Length];
    }
}
