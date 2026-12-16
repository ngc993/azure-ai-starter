using Dapper;
using Npgsql;

namespace AI.Enterprise.Database.Bootstrap;

public static class InitializationLock
{
    public static async Task RunSecretInitializationAsync(NpgsqlDataSource dataSource, Func<Task> initialize, CancellationToken cancellationToken = default)
    {
        // All application initializers sharing this database serialize the
        // existence check and Key Vault write. No secret values enter PostgreSQL.
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(784193011)",
            transaction: transaction, commandTimeout: 120, cancellationToken: cancellationToken));
        await initialize();
    }
}
