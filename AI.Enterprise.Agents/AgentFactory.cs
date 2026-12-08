using System.Data.Common;
using AI.Enterprise.Agents.Middleware;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Agents.Tools;
using Azure.AI.Projects;
using Azure.Core;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.Agents;

internal sealed class AgentFactory(IConfiguration configuration)
{
    private readonly TokenCredential credential = CreateCredential(configuration);

    public AIAgent Create(AgentDefinition options, string mode = "work")
    {
        if (string.IsNullOrWhiteSpace(options.Name) || string.IsNullOrWhiteSpace(options.SystemPrompt) ||
            string.IsNullOrWhiteSpace(options.DeploymentName))
        {
            throw new InvalidOperationException("Agent name, system prompt, and deployment name must be configured.");
        }

        var connectionString = configuration.GetConnectionString("ai-enterprise")
            ?? throw new InvalidOperationException("The Foundry project connection is not configured.");
        var connection = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var endpoint = connection["Endpoint"]?.ToString()
            ?? throw new InvalidOperationException("The Foundry project endpoint is not configured.");

        var mcpTools = new McpTools(configuration, mode);
        var webSearch = new WebSearch(configuration);
        var agent = new AIProjectClient(new Uri(endpoint), credential)
            .AsAIAgent(
                model: options.DeploymentName,
                name: options.Name,
                instructions: options.SystemPrompt,
                tools: options.Kind == "router" ? null : mode == "personal"
                    ? string.IsNullOrWhiteSpace(configuration["PERSONAL_MCP_URL"])
                        ? [AIFunctionFactory.Create(webSearch.SearchAsync)]
                        : [AIFunctionFactory.Create(webSearch.SearchAsync), AIFunctionFactory.Create(mcpTools.GetDailyWellbeingTipAsync)]
                    : options.UseMcpTools ? [AIFunctionFactory.Create(mcpTools.GetUtcTimeAsync)] : null,
                clientFactory: client => client.AsBuilder()
                    .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Extensions.AI")
                    .Build())
            .AsBuilder()
            .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI");

        if (options.UseGreetingMiddleware)
        {
            agent.Use(runFunc: GreetingMiddleware.RunAsync, runStreamingFunc: GreetingMiddleware.RunStreamingAsync);
        }

        return agent.Build();
    }

    private static TokenCredential CreateCredential(IConfiguration configuration) => configuration["Foundry:CredentialSource"] switch
    {
        "InteractiveBrowser" => new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
        {
            TenantId = configuration["Foundry:TenantId"]
        }),
        null or "Default" => new DefaultAzureCredential(),
        var source => throw new InvalidOperationException($"Unsupported Foundry credential source: {source}.")
    };
}
