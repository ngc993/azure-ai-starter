using AI.Enterprise.Core;
using ModelContextProtocol.Server;
using System.ComponentModel;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapMcp("/mcp");
app.Run();

[McpServerToolType]
public static class FlowTools
{
    [McpServerTool(Name = "check_flow"), Description("Verifica il percorso dall'API al server MCP.")]
    public static string CheckFlow(string source) => FlowCheck.Message(source);
}
