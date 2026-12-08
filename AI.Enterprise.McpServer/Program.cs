using System.ComponentModel;
using System.Data.Common;
using Azure.AI.Projects;
using Azure.Core;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddSingleton<AIAgent>(services =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("ai-enterprise")
        ?? throw new InvalidOperationException("The Foundry project connection is not configured.");
    var connection = new DbConnectionStringBuilder { ConnectionString = connectionString };
    var endpoint = connection["Endpoint"]?.ToString()
        ?? throw new InvalidOperationException("The Foundry project endpoint is not configured.");

    TokenCredential credential = configuration["Foundry:CredentialSource"] switch
    {
        "InteractiveBrowser" => new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
        {
            TenantId = configuration["Foundry:TenantId"]
        }),
        null or "Default" => new DefaultAzureCredential(),
        var source => throw new InvalidOperationException($"Unsupported Foundry credential source: {source}.")
    };

    return new AIProjectClient(new Uri(endpoint), credential)
        .AsAIAgent(
            model: "gpt-61-terra",
            name: "EnterpriseAssistant",
            instructions: "You are a helpful and concise assistant.",
            clientFactory: client => client.AsBuilder()
                .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Extensions.AI")
                .Build())
        .AsBuilder()
        .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI")
        .Build();
});
builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapMcp("/mcp");
app.Run();

[McpServerToolType]
public static class ChatTools
{
    [McpServerTool(Name = "ask"), Description("Send a message to the assistant.")]
    public static async Task<string> Ask(string message, AIAgent agent, CancellationToken cancellationToken)
    {
        var response = await agent.RunAsync(message, cancellationToken: cancellationToken);
        return response.ToString();
    }
}
