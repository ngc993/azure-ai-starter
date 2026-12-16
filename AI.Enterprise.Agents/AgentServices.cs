using AI.Enterprise.Agents.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace AI.Enterprise.Agents;

public static class AgentServices
{
    public static IServiceCollection AddAgentServices(this IServiceCollection services)
    {
        services.AddSingleton<IAgentFactory, AgentFactory>();
        services.AddSingleton<AgentStore>();
        services.AddSingleton<MessageMetadataStore>();
        services.AddSingleton<FoundryConversations>();
        services.AddSingleton<AgentRunner>();
        return services;
    }
}

