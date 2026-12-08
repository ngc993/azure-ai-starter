using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;
using StackExchange.Redis;

namespace AI.Enterprise.Agents.Persistence;

public sealed class AgentStore(NpgsqlDataSource dataSource, IOptions<DefaultAgentOptions> initialOptions, IConfiguration configuration, IConnectionMultiplexer redis)
{
    private const string CacheKey = "agents:definitions";
    private const string VersionKey = "agents:version";
    private const string LockKey = "agents:load-lock";
    public const string DefaultAgentId = "enterprise-assistant";
    public const string TechnicalAgentId = "technical-support";
    public const string RouterAgentId = "agent-router";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var schema = new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(784193010);
            CREATE TABLE IF NOT EXISTS agents (
                id text PRIMARY KEY,
                name text NOT NULL,
                system_prompt text NOT NULL,
                deployment_name text NOT NULL,
                use_greeting_middleware boolean NOT NULL,
                use_mcp_tools boolean NOT NULL
            );
            ALTER TABLE agents ADD COLUMN IF NOT EXISTS description text NOT NULL DEFAULT '';
            ALTER TABLE agents ADD COLUMN IF NOT EXISTS kind text NOT NULL DEFAULT 'specialist';
            ALTER TABLE agents ADD COLUMN IF NOT EXISTS enabled boolean NOT NULL DEFAULT true;
            UPDATE agents SET description = 'General-purpose assistance for questions outside a specialist domain.'
                WHERE id = 'enterprise-assistant' AND description = '';
            """, connection, transaction))
        {
            await schema.ExecuteNonQueryAsync(cancellationToken);
        }

        var options = initialOptions.Value;
        await SeedAsync(connection, transaction, ReadSeed("EnterpriseAssistant", new AgentDefinition(
            DefaultAgentId, options.Name, "General-purpose assistance for questions outside a specialist domain.",
            options.SystemPrompt, options.DeploymentName, "specialist", true,
            options.UseGreetingMiddleware, options.UseMcpTools)), cancellationToken);
        await SeedAsync(connection, transaction, ReadSeed("TechnicalSupport", new AgentDefinition(
            TechnicalAgentId, "TechnicalSupport", "Software development, debugging, cloud infrastructure, and technical support.",
            "You are a technical support assistant. Provide clear, accurate, practical technical guidance.",
            options.DeploymentName, "specialist", true, true, true)), cancellationToken);
        await SeedAsync(connection, transaction, ReadSeed("AgentRouter", new AgentDefinition(
            RouterAgentId, "AgentRouter", "Selects the best specialist for a user request.",
            "Choose the most suitable specialist based on the request and available specialist descriptions.",
            options.DeploymentName, "router", true, true, false)), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await InvalidateAsync();
    }

    private AgentDefinition ReadSeed(string sectionName, AgentDefinition defaults)
    {
        var settings = configuration.GetSection($"Agents:{sectionName}");
        return defaults with
        {
            Name = settings["Name"] ?? defaults.Name,
            Description = settings["Description"] ?? defaults.Description,
            SystemPrompt = settings["SystemPrompt"] ?? defaults.SystemPrompt,
            DeploymentName = settings["DeploymentName"] ?? defaults.DeploymentName,
            Enabled = settings.GetValue<bool?>("Enabled") ?? defaults.Enabled,
            UseGreetingMiddleware = settings.GetValue<bool?>("UseGreetingMiddleware") ?? defaults.UseGreetingMiddleware,
            UseMcpTools = settings.GetValue<bool?>("UseMcpTools") ?? defaults.UseMcpTools
        };
    }

    private static async Task SeedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, AgentDefinition agent, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO agents (id, name, description, system_prompt, deployment_name, kind, enabled, use_greeting_middleware, use_mcp_tools)
            VALUES (@id, @name, @description, @prompt, @deployment, @kind, @enabled, @greeting, @tools)
            ON CONFLICT (id) DO NOTHING;
            """, connection, transaction);
        command.Parameters.AddWithValue("id", agent.Id);
        command.Parameters.AddWithValue("name", agent.Name);
        command.Parameters.AddWithValue("description", agent.Description);
        command.Parameters.AddWithValue("prompt", agent.SystemPrompt);
        command.Parameters.AddWithValue("deployment", agent.DeploymentName);
        command.Parameters.AddWithValue("kind", agent.Kind);
        command.Parameters.AddWithValue("enabled", agent.Enabled);
        command.Parameters.AddWithValue("greeting", agent.UseGreetingMiddleware);
        command.Parameters.AddWithValue("tools", agent.UseMcpTools);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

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
                    redis.call('SET', KEYS[2], ARGV[2])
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

    private async Task<List<AgentDefinition>> LoadAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT id, name, description, system_prompt, deployment_name, kind, enabled, use_greeting_middleware, use_mcp_tools FROM agents ORDER BY id");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var agents = new List<AgentDefinition>();
        while (await reader.ReadAsync(cancellationToken)) agents.Add(ReadAgent(reader));
        return agents;
    }

    public async Task<AgentDefinition?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        return (await ListAsync(cancellationToken)).FirstOrDefault(agent => agent.Id == id);
    }

    public async Task<bool> UpdateAsync(string id, UpdateAgentRequest request, CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE agents SET name = @name, description = @description, system_prompt = @prompt, deployment_name = @deployment,
                enabled = @enabled, use_greeting_middleware = @greeting, use_mcp_tools = @tools WHERE id = @id
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("name", request.Name!);
        command.Parameters.AddWithValue("description", request.Description!);
        command.Parameters.AddWithValue("prompt", request.SystemPrompt!);
        command.Parameters.AddWithValue("deployment", request.DeploymentName!);
        command.Parameters.AddWithValue("enabled", request.Enabled);
        command.Parameters.AddWithValue("greeting", request.UseGreetingMiddleware);
        command.Parameters.AddWithValue("tools", request.UseMcpTools);
        var updated = await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        if (updated) await InvalidateAsync();
        return updated;
    }

    private async Task InvalidateAsync() => await redis.GetDatabase().ScriptEvaluateAsync("""
        redis.call('SET', KEYS[1], ARGV[1])
        return redis.call('DEL', KEYS[2])
        """, [VersionKey, CacheKey], [Guid.NewGuid().ToString("N")]);

    private static AgentDefinition ReadAgent(NpgsqlDataReader reader) =>
        new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8));
}
