using AI.Enterprise.Agents.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace AI.Enterprise.Agents;

public static class AgentServices
{
    public static IServiceCollection AddAgentServices(this IServiceCollection services)
    {
        services.AddOptions<DefaultAgentOptions>()
            .BindConfiguration(DefaultAgentOptions.SectionName);
        services.AddSingleton<AgentFactory>();
        services.AddSingleton<AgentStore>();
        services.AddSingleton(provider => new AgentRunner(
            provider.GetRequiredService<AgentStore>(),
            provider.GetRequiredService<AgentFactory>()));
        return services;
    }
}
