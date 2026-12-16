using AI.Enterprise.Core;
using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Users;

internal sealed class UserPreferencesRepository(NpgsqlDataSource dataSource) : IUserPreferencesRepository
{
    public async Task<UserPreferences> GetAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<PreferenceRow>(new CommandDefinition("""
            SELECT default_mode AS "DefaultMode", motion AS "Motion" FROM user_preferences
            WHERE tenant_id = @tenantId AND user_id = @userId
            """, new { tenantId, userId }, cancellationToken: cancellationToken));
        return row is null ? new() : new(row.DefaultMode, row.Motion);
    }

    public async Task<UserPreferences> UpdateAsync(Guid tenantId, Guid userId, UpdateUserPreferencesRequest request, CancellationToken cancellationToken)
    {
        if (!request.IsValid()) throw new ArgumentException("Invalid user preferences.", nameof(request));
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        // Omitted fields keep their saved values, including under concurrent
        // updates from different devices. A single upsert handles first use.
        var row = await connection.QuerySingleAsync<PreferenceRow>(new CommandDefinition("""
            INSERT INTO user_preferences (tenant_id, user_id, default_mode, motion)
            VALUES (@tenantId, @userId, COALESCE(@DefaultMode, 'work'), COALESCE(@Motion, 'system'))
            ON CONFLICT (tenant_id, user_id) DO UPDATE SET
                default_mode = COALESCE(@DefaultMode, user_preferences.default_mode),
                motion = COALESCE(@Motion, user_preferences.motion), updated_at = now()
            RETURNING default_mode AS "DefaultMode", motion AS "Motion"
            """, new { tenantId, userId, request.DefaultMode, request.Motion }, cancellationToken: cancellationToken));
        return new(row.DefaultMode, row.Motion);
    }

    private sealed class PreferenceRow
    {
        public string DefaultMode { get; set; } = "work";
        public string Motion { get; set; } = "system";
    }
}
