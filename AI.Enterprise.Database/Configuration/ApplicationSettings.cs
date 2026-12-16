using Dapper;
using Npgsql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace AI.Enterprise.Database.Configuration;

public static class ApplicationSettings
{
    // Resource connections, credentials and identities must remain bootstrap inputs.
    public static bool IsApplicationKey(string key)
    {
        if (key.Equals("Chat:MaxMessageLength", StringComparison.OrdinalIgnoreCase)
            || key.Equals("Foundry:CompactionThreshold", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = key.Split(':');
        return parts.Length == 3 && parts[0].Equals("Agents", StringComparison.OrdinalIgnoreCase)
            && new[] { "Name", "Description", "SystemPrompt", "DeploymentName", "Mode", "Icon", "Enabled", "UseGreetingMiddleware", "UseMcpTools" }
                .Contains(parts[2], StringComparer.OrdinalIgnoreCase);
    }

    public static async Task AddDatabaseApplicationConfigurationAsync(this IHostApplicationBuilder builder, CancellationToken cancellationToken = default)
    {
        var connectionString = builder.Configuration.GetConnectionString("agentdb")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:agentdb before loading application settings.");
        var environment = builder.Configuration["ApplicationConfiguration:Environment"] ?? builder.Environment.EnvironmentName;
        await using var source = NpgsqlDataSource.Create(connectionString);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<SettingRow>(new CommandDefinition("""
            SELECT key AS "Key", value AS "Value" FROM application_settings
            WHERE environment = '' OR environment = @environment
            ORDER BY CASE WHEN environment = '' THEN 0 ELSE 1 END, key
            """, new { environment }, cancellationToken: cancellationToken));
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
            if (IsApplicationKey(row.Key)) values[row.Key] = row.Value;
        builder.Configuration.AddInMemoryCollection(values);
    }

    private sealed class SettingRow
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
    }
}
