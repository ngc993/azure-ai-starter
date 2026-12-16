using System.Data.Common;
using AI.Enterprise.Core;
using AI.Enterprise.Agents.Middleware;
using Azure.AI.Projects;
using Azure.Core;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.Agents;

public interface IAgentFactory
{
    AIAgent Create(AgentDefinition options, string mode = "work");
    AgentExecution CreateExecution(AgentDefinition options, IReadOnlyList<AITool> tools);
}

public sealed record AgentExecution(ChatClientAgent SessionAgent, AIAgent Agent);

internal sealed class AgentFactory(IConfiguration configuration, TokenCredential credential) : IAgentFactory
{
    public AIAgent Create(AgentDefinition options, string mode = "work") => CreateExecution(options, []).Agent;

    public AgentExecution CreateExecution(AgentDefinition options, IReadOnlyList<AITool> tools)
    {
        if (string.IsNullOrWhiteSpace(options.Name) || string.IsNullOrWhiteSpace(options.SystemPrompt) ||
            string.IsNullOrWhiteSpace(options.DeploymentName))
            throw new InvalidOperationException("Agent name, system prompt, and deployment name must be configured.");

        var connectionString = configuration.GetConnectionString("ai-enterprise")
            ?? throw new InvalidOperationException("The Foundry project connection is not configured.");
        var connection = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var endpoint = connection["Endpoint"]?.ToString()
            ?? throw new InvalidOperationException("The Foundry project endpoint is not configured.");

        var sessionAgent = new AIProjectClient(new Uri(endpoint), credential)
            .AsAIAgent(
                model: options.DeploymentName,
                name: options.Name,
                instructions: options.SystemPrompt,
                tools: tools.ToList(),
                clientFactory: client => client.AsBuilder()
                    .UseFunctionInvocation(configure: invocation => invocation.MaximumIterationsPerRequest = 8)
                    .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Extensions.AI")
                    .Build());

        var builder = sessionAgent.AsBuilder().UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI");
        if (options.UseGreetingMiddleware)
            builder.Use(runFunc: GreetingMiddleware.RunAsync, runStreamingFunc: GreetingMiddleware.RunStreamingAsync);
        return new AgentExecution(sessionAgent, builder.Build());
    }
}
