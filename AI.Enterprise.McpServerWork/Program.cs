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
public static class TimeTools
{
    [McpServerTool(Name = "get_utc_time"), Description("Get the current date and time in UTC.")]
    public static string GetUtcTime() => DateTimeOffset.UtcNow.ToString("O");
}
