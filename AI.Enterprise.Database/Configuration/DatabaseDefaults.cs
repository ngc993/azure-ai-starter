using System.Text.Json;
using AI.Enterprise.Core;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace AI.Enterprise.Database.Configuration;

public static class DatabaseDefaults
{
    public static async Task SeedAsync(NpgsqlDataSource source, IConfiguration defaults, string environment, CancellationToken cancellationToken = default)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        foreach (var setting in defaults.AsEnumerable().OrderBy(item => item.Key, StringComparer.Ordinal))
            if (setting.Value is not null && ApplicationSettings.IsApplicationKey(setting.Key))
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO application_settings (key, environment, value) VALUES (@Key, '', @Value)
                    ON CONFLICT (key, environment) DO NOTHING
                    """, new { setting.Key, setting.Value }, transaction, cancellationToken: cancellationToken));

        var rows = await connection.QueryAsync<SettingRow>(new CommandDefinition("""
            SELECT key AS "Key", value AS "Value" FROM application_settings
            WHERE environment = '' OR environment = @environment
            ORDER BY CASE WHEN environment = '' THEN 0 ELSE 1 END, key
            """, new { environment }, transaction, cancellationToken: cancellationToken));
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows) values[row.Key] = row.Value;
        var effective = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        foreach (var (section, id, kind, mode, icon) in new[]
        {
            ("EnterpriseAssistant", "enterprise-assistant", "specialist", "work", "bot"),
            ("TechnicalSupport", "technical-support", "specialist", "work", "bot"),
            ("PersonalAssistant", "personal-assistant", "specialist", "personal", "sparkles"),
            ("AgentRouter", "agent-router", "router", "both", "bot")
        })
        {
            if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM agent_definitions WHERE environment = @environment AND id = @id)",
                new { environment, id }, transaction, cancellationToken: cancellationToken))) continue;
            var settings = effective.GetSection("Agents:" + section);
            var definition = new AgentDefinition(id, Required(settings, "Name"), Required(settings, "Description"),
                Required(settings, "SystemPrompt"), Required(settings, "DeploymentName"), kind,
                settings.GetValue<bool>("Enabled"), settings.GetValue<bool>("UseGreetingMiddleware"),
                settings.GetValue<bool>("UseMcpTools"), settings["Icon"] ?? icon, kind == "router" ? "both" : settings["Mode"] ?? mode);
            if (!AgentConfigurationRules.IsModeAllowed(definition.Kind, definition.Mode))
                throw new InvalidOperationException($"The seed mode for agent '{id}' is invalid.");
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO agent_definitions (environment, id, definition) VALUES (@environment, @id, CAST(@Json AS jsonb))
                ON CONFLICT (environment, id) DO NOTHING
                """, new { environment, id, Json = JsonSerializer.Serialize(definition) }, transaction, cancellationToken: cancellationToken));
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private static string Required(IConfiguration section, string key) => !string.IsNullOrWhiteSpace(section[key])
        ? section[key]! : throw new InvalidOperationException($"Missing database default '{key}'.");

    private sealed class SettingRow
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
    }
}
