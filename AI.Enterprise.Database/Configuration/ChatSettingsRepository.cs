using System.Globalization;
using AI.Enterprise.Core;
using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Configuration;

internal sealed class ChatSettingsRepository(NpgsqlDataSource dataSource) : IChatSettingsRepository
{
    public async Task<ChatSettings> GetAsync(string environment, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var value = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition("""
            SELECT value FROM application_settings
            WHERE key = 'Chat:MaxMessageLength' AND (environment = '' OR environment = @environment)
            ORDER BY CASE WHEN environment = '' THEN 0 ELSE 1 END DESC LIMIT 1
            """, new { environment }, cancellationToken: cancellationToken));
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) || !ChatSettings.IsValid(length))
            throw new InvalidOperationException("The database chat character limit must be an integer between 64 and 100000.");
        return new(length);
    }

    public async Task<ChatSettings> UpdateAsync(string environment, int maxMessageLength, CancellationToken cancellationToken)
    {
        if (!ChatSettings.IsValid(maxMessageLength)) throw new ArgumentOutOfRangeException(nameof(maxMessageLength));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO application_settings (key, environment, value) VALUES ('Chat:MaxMessageLength', @environment, @Value)
            ON CONFLICT (key, environment) DO UPDATE SET value = EXCLUDED.value
            """, new { environment, Value = maxMessageLength.ToString(CultureInfo.InvariantCulture) }, cancellationToken: cancellationToken));
        return new(maxMessageLength);
    }
}
