# PostgreSQL persistence and configuration

`AI.Enterprise.Database` owns application SQL, Dapper repositories, embedded DbUp
migrations, startup settings loading, and create-only defaults. Core contains
repository contracts and shared models without database dependencies. Hosts
register the pooled `NpgsqlDataSource`; Text API calls `AddEnterpriseDatabase()`
to register repositories. Connections are opened per operation and disposed.
Dapper `CommandDefinition` propagates cancellation. Attachment binding uses an
explicit transaction and checks the updated row count so partial binds roll back.

## Schema and initialization

The one-shot `AI.Enterprise.Database.Migrator` applies numbered embedded scripts
and then seeds missing application settings and four agent definitions. Applied
scripts are journaled by DbUp. Add new scripts; do not rename or modify scripts
already applied to an environment. The journal does not validate checksums.

The baseline creates response metadata and attachment references. Migration 0002
adds `application_settings` and `agent_definitions`. Settings use .NET key names,
a shared empty environment, and optional per-environment overrides. Agent
records include the full JSON definition and an optimistic-concurrency version.
See `../AI.Enterprise.AppHost/CONFIGURATION.md` for supported settings, precedence,
bootstrap configuration, and secret handling.

Migration 0003 adds `user_preferences`, keyed by both Entra tenant and user IDs.
The authenticated profile API reads defaults for new users and saves partial
updates using Dapper. Different-field concurrent changes preserve each other;
same-field changes use last-write-wins. No account preference values are stored
in browser storage. Include cross-user/cross-tenant isolation, partial-update
concurrency, allowed-value constraints, defaults, and restart persistence in the
proposed integration checks below.

Default inserts use `ON CONFLICT DO NOTHING`. Existing settings and Admin edits
are preserved. Settings and agents are seeded in one transaction after schema
migration; a failed seed rolls back and can be retried on the next run. Configured
defaults are packaged from demo AppHost appsettings and can be supplied by Aspire
through `DatabaseSeed:Values`. No external configuration import is performed.

The migrator reads `ConnectionStrings:agentdb` and returns exit code 0 on success
or 1 on failure. An advisory transaction lock serializes DbUp journal inspection
and schema execution across processes. A dedicated connection holds the lock
while DbUp uses its own connection and transaction. The pool must allow at least
two connections. Lock acquisition has a 120-second command timeout. Cancellation
is supported while acquiring the lock; DbUp applies scripts synchronously.

DbUp receives the configured datasource through `PostgresqlConnectionManager`;
it does not reconstruct a connection from its potentially redacted connection
string. The host owns the datasource. Scripts that cannot run within a transaction
require a deliberate migration strategy change before adding them.

## Installation and deployment

Aspire exposes the physical `ai_enterprise` database as `agentdb`. It does not
import or delete the previous physical database. The baseline assumes an empty
database; existing installations using this migration journal receive migration
0002 on their next run. Conflicting unjournaled tables cause a migration failure.

Aspire starts `database-migrator` after PostgreSQL. Text, Voice and both MCP
servers wait for its successful exit before loading settings from the database.
The settings loader uses a short-lived startup datasource from the bootstrap
connection string; it does not depend on Azure credentials. Standalone services
must supply `ConnectionStrings__agentdb` securely and run the migrator first:

```powershell
dotnet run --project AI.Enterprise.Database.Migrator
dotnet run --project AI.Enterprise.TextApi
```

For Azure Container Apps, AppHost publishes the migrator as a manual job. The
release pipeline must start it and wait for successful completion before rolling
out dependent services. Local `WaitForCompletion` is not a production deployment
gate. Give the migrator DDL and data-initialization permissions and runtime
principals only the required data permissions. Configure grants/default
privileges when these are separate database roles.

The services retain Blob Storage compensation and best-effort response metadata
handling. Agent definitions are cached in Redis and invalidated by Admin updates.
Admin writes compare database versions and return HTTP 409 on a concurrent change.
Response metadata records the agent icon at response time. Database settings and
agent records do not contain secret values; Azure secrets stay in Key Vault.

## Proposed verification (requires approval)

- Build `AI.Enterprise.slnx` to restore and compile the complete graph.
- Apply migrations to disposable empty PostgreSQL twice: first creates tables,
  journal entries and defaults; second changes no existing defaults.
- Upgrade a disposable database with migration 0001 already journaled.
- Run concurrent migrators and verify transactional, create-only initialization.
- Customize settings and agent definitions and confirm restart preserves them.
- Exercise per-environment settings precedence and agent access restrictions.
- Test optimistic agent updates, nullable deployment metadata, JSON tools/icons,
  cross-conversation/mode attachments, binding rollback, and draft deletion.
- Force transactional failure and confirm exit code 1 blocks dependent services.

These are proposed checks, not evidence that checks ran.
