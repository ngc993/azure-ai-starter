using System.Text.Json;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

using StackExchange.Redis;

namespace AI.Enterprise.Agents.Persistence;

public sealed class AgentStore(IConfiguration configuration, IConnectionMultiplexer redis, IAgentRepository repository,
    IHostEnvironment environment, ToolRegistry tools)
{

    private string Label => configuration["ApplicationConfiguration:Environment"] ?? environment.EnvironmentName;
    private string CacheKey => $"agents:database:definitions:{Label}";
    private string VersionKey => $"agents:database:version:{Label}";
    private string LockKey => $"agents:database:load-lock:{Label}";
    public const string DefaultAgentId = "enterprise-assistant";
    public const string TechnicalAgentId = "technical-support";
    public const string PersonalAgentId = "personal-assistant";
    public const string RouterAgentId = "agent-router";

    public Task InitializeAsync(CancellationToken cancellationToken = default) => InvalidateAsync();

    public async Task<IReadOnlyList<AgentDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        var cache = redis.GetDatabase();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cached = await cache.StringGetAsync(CacheKey);
            if (cached.HasValue) return JsonSerializer.Deserialize<List<AgentDefinition>>(cached.ToString())!;

            var lockToken = Guid.NewGuid().ToString("N");
            if (!await cache.LockTakeAsync(LockKey, lockToken, TimeSpan.FromSeconds(30)))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
                continue;
            }

            try
            {
                cached = await cache.StringGetAsync(CacheKey);
                if (cached.HasValue) return JsonSerializer.Deserialize<List<AgentDefinition>>(cached.ToString())!;

                var version = (await cache.StringGetAsync(VersionKey)).ToString();
                var agents = await LoadAsync(cancellationToken);
                var stored = (long)await cache.ScriptEvaluateAsync("""
                    if (redis.call('GET', KEYS[1]) or '') ~= ARGV[1] then return 0 end
                    redis.call('SET', KEYS[2], ARGV[2], 'EX', 60)
                    return 1
                    """, [VersionKey, CacheKey], [version, JsonSerializer.Serialize(agents)]);
                if (stored == 1) return agents;
            }
            finally
            {
                await cache.LockReleaseAsync(LockKey, lockToken);
            }
        }
    }

    private async Task<List<AgentDefinition>> LoadAsync(CancellationToken cancellationToken) =>
        (await repository.ListAsync(Label, cancellationToken)).ToList();

    public async Task<AgentDefinition?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        return (await ListAsync(cancellationToken)).FirstOrDefault(agent => agent.Id == id);
    }

    public async Task<bool> UpdateAsync(string id, UpdateAgentRequest request, CancellationToken cancellationToken = default)
    {
        var stored = await repository.GetAsync(Label, id, cancellationToken);
        if (stored is null) return false;
        var existing = stored.Definition;
        var updated = existing with { Name = request.Name!, Description = request.Description!, SystemPrompt = request.SystemPrompt!,
            DeploymentName = request.DeploymentName!, Enabled = request.Enabled, UseGreetingMiddleware = request.UseGreetingMiddleware,
            UseMcpTools = request.UseMcpTools, Icon = request.Icon ?? existing.Icon, Mode = request.Mode ?? existing.Mode,
            Access = request.Access ?? existing.Access, AllowedGroupIds = request.AllowedGroupIds ?? existing.AllowedGroupIds,
            AllowedMcpTools = request.AllowedMcpTools ?? existing.AllowedMcpTools };
        if (!AgentAccess.IsValid(updated.Access, updated.AllowedGroupIds))
            throw new ArgumentException("Select all users or provide up to 100 valid Microsoft Entra group object IDs.");
        if (updated.Kind == AgentConfigurationRules.RouterKind && updated.UseMcpTools)
            throw new ArgumentException("MCP tools are not available for the router.");
        if (!tools.IsAgentMcpSelectionValid(updated.Kind, updated.Mode, updated.AllowedMcpTools))
            throw new ArgumentException("Select only supported MCP functionalities for this agent's conversation mode, without duplicates.");

        if (!await repository.UpdateAsync(Label, updated, stored.Version, cancellationToken))
            throw new AgentConcurrencyException();
        await InvalidateAsync();
        return true;
    }

    private async Task InvalidateAsync() => await redis.GetDatabase().ScriptEvaluateAsync("""
        redis.call('SET', KEYS[1], ARGV[1])
        return redis.call('DEL', KEYS[2])
        """, [VersionKey, CacheKey], [Guid.NewGuid().ToString("N")]);

}
