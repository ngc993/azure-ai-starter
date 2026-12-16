using Dapper;
using DbUp;
using DbUp.Postgresql;
using Npgsql;

namespace AI.Enterprise.Database.Migrations;

public static class DatabaseMigrator
{
    public static async Task MigrateAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken = default)
    {
        // Keep this transaction open while DbUp uses its own connection. This lock
        // serializes journal inspection and all scripts across migrator processes.
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var migrationLock = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(784193010)",
            transaction: migrationLock, commandTimeout: 120, cancellationToken: cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();

        // Reuse the configured data source. Its public connection string can omit
        // the password and cannot reproduce configured credential providers.
        var result = DeployChanges.To.PostgresqlDatabase(new PostgresqlConnectionManager(dataSource))
            .WithScriptsEmbeddedInAssembly(typeof(DatabaseMigrator).Assembly)
            .WithTransaction()
            .LogToConsole()
            .Build()
            .PerformUpgrade();
        if (!result.Successful) throw new InvalidOperationException("Database migration failed.", result.Error);
    }
}
