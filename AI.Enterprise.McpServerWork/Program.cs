using System.ComponentModel;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapMcp("/mcp");
if (builder.Configuration.GetValue<bool>("Mcp:EnableLegacyRootEndpoint")) app.MapMcp("/");
app.Run();

[McpServerToolType]
public static class TimeTools
{
    [McpServerTool(Name = "get_utc_time"), Description("Get the current date and time in UTC.")]
    public static string GetUtcTime() => DateTimeOffset.UtcNow.ToString("O");
}
