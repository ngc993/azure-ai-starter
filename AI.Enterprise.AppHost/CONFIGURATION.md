# Application configuration

PostgreSQL is the source of application settings and agent definitions. Access
uses Dapper in `AI.Enterprise.Database`; schema changes use DbUp. The
`database-migrator` resource applies migrations and inserts missing defaults
before Text or Voice starts. The MCP servers do not load database configuration
and have no dependency on migration, Key Vault or Azure credentials. There is no separate
configuration service or configuration initialization job.

## Settings and precedence

`application_settings` contains `(key, environment, value)`. Keys use .NET
configuration paths such as `Chat:MaxMessageLength`, without a provider prefix.
An empty environment identifies a shared default. The current environment's
value overrides the shared value. `ApplicationConfiguration:Environment` selects
the scope; otherwise the hosting environment name is used. Services load general settings at startup and must restart after a change. The chat character limit is read live for each new request and does not require a restart.

Database settings override demo appsettings and inherited runtime settings for
explicitly supported application keys. The allowlist in
`ApplicationSettings.IsApplicationKey` currently includes the chat character
limit, the reserved compaction setting, and non-secret agent defaults. Compaction
is still not applied by the Agent Framework execution path. Extend the allowlist
when adding application settings; do not add credentials or resource connection
information. Agent Admin reads and writes the actual definitions described below.

The migrator packages the AppHost's demo appsettings. Aspire forwards configured
application defaults as `DatabaseSeed:Values` overrides for first initialization.
Inserts use `ON CONFLICT DO NOTHING`, so existing database settings and agent
records are never overwritten by a restart. Partial default initialization is
transactional and can be retried. No existing external configuration values are
imported automatically.

## Agent definitions

`agent_definitions` contains `(environment, id, definition, version)`. The JSON
stores the full definition, including mode, icon, access policy, group IDs and
middleware toggles. The migrator inserts the four missing default agents per
environment using the effective database default settings. Existing definitions
are preserved. Admin edits use optimistic version checks; a concurrent edit
returns HTTP 409. Redis caches definitions for up to 60 seconds and is invalidated
on application edits. Direct database changes may take up to 60 seconds to appear.

Specialists can store an `AllowedMcpTools` array in their existing definition JSON.
Admin exposes a mode-specific checklist when MCP is enabled. Null preserves
legacy mode-wide MCP access; an empty array permits no MCP functions. An explicit
selection is enforced during both model tool registration and tool execution,
and omitted update fields preserve saved restrictions. Disabling MCP retains the
selection, while changing mode in Admin clears it. Personal web search and Voice
tool configuration remain independent. See `../AI.Enterprise.Toolbox/README.md`.

## User preferences

The `user_preferences` table stores default conversation mode and animation
preference per Microsoft Entra tenant/user pair. `GET /api/profile/preferences`
and `PATCH /api/profile/preferences` require ProfileUser authorization and derive
ownership exclusively from the validated token's `tid` and `oid` claims. Requests
cannot select another user's record. Responses use private, no-store caching.
Users without a saved row receive Work and device-based motion defaults.

PATCH accepts `defaultMode` (work/personal), `motion` (system/full/reduced), or
both. Empty and invalid updates return HTTP 400. Each upsert preserves omitted
fields atomically; concurrent changes to the same field are last-write-wins.
The database constrains allowed values and keys records by both tenant and user.

The web provider loads preferences after authentication and before App mounts,
so the initial conversation mode comes from the database. Saves are applied in
the UI after server confirmation and have loading/error feedback. Preferences
are reloaded when focus or visibility returns. The new default mode applies on
the next workspace load without resetting an active conversation; updated motion
preferences apply to the current workspace. No real-time cross-device push is
provided. Legacy browser preference keys are not read or imported because they
were not tied to an authenticated account. No new preference values are persisted
in localStorage or sessionStorage. Profile photographs continue using the
existing per-user Blob Storage implementation.

Migration `0003_UserPreferences.sql` creates the table. The usual Aspire
database-migrator must finish before the API starts. Suggested checks, requiring
approval: two users and two tenants must remain isolated; unauthenticated access
must fail; partial updates must preserve omitted fields under concurrent writes;
invalid values must fail; preferences must survive restart and another device;
initial mode, motion changes and failed-save feedback must match server state.

## Bootstrap and secrets

Connection strings, service discovery, Azure credential selection, tenant and
identity information, deployment names used to construct infrastructure, resource
SKUs, and environment names are bootstrap inputs. They remain in Aspire-generated
configuration, environment variables, secret providers, or demo appsettings. The
AppHost does not read the database before constructing its resource graph.
Changing runtime database defaults cannot reconfigure provisioned Azure resources.

Secrets remain in Key Vault. The Text API retrieves `admin-group-id` directly
from the `application-secrets` vault using the centralized application credential.
A missing or invalid secret disables administration; denied access fails startup.
The secret must be a non-empty Microsoft Entra security group object ID, and the
user's API token must contain that group. Key Vault access remains independent of
database access. No generic secret-reference resolver is provided by the database
settings loader.

Aspire runs `AI.Enterprise.Secrets.Initializer` after Key Vault provisioning and
database migration, before Text API. It creates `admin-group-id` only when no
secret versions exist, using the `admin-group-id` Aspire secret parameter. Supply
the initial value as `Parameters:admin-group-id` in AppHost user-secrets or the
deployment's secret parameters; never put the real group ID in demo appsettings.
Existing secrets and versions are preserved. In production the initializer uses
a separate user-assigned identity with Key Vault Secrets Officer; applications
retain Secrets User. See `../AI.Enterprise.Secrets.Initializer/README.md` for
locking, disabled/expired secrets, soft-delete, and the external-writer limitation.

Development Azure access uses Azure CLI. Production uses the provisioned
user-assigned managed identity for Azure services. PostgreSQL uses its own
Aspire-provided credentials; generated infrastructure passwords remain bootstrap
connection details and are not moved into Key Vault by this change. Appsettings
must contain demo values only.

## Resource SKUs

AppHost reads `Azure:Resources:<Resource>:Sku` from bootstrap configuration.
Current resources are KeyVault (`standard`), Storage (`Standard_LRS`), Foundry
(`S0`), ChatModel, RealtimeModel and TranscriptionModel (`GlobalStandard`). Model
availability depends on region and quota. PostgreSQL and Redis are container
resources and have no Azure managed-service SKU in this application.

## Local and deployment use

Run Aspire as usual; Text and Voice wait for migration, and Text also waits for
secret initialization. Standalone Text and Voice services need `ConnectionStrings:agentdb` and must run
`AI.Enterprise.Database.Migrator` first. The published migrator is an Azure
Container Apps manual job: release tooling must execute it successfully before
rolling out the services. See `../AI.Enterprise.Database/README.md` for migration
policy, permissions and proposed verification.

Tool execution bootstrap settings and optional development MCP integration are
documented in `../AI.Enterprise.Toolbox/README.md`. These settings remain outside
the application-settings database allowlist. Direct MCP is the default in all
environments, and `Toolbox:UseDevelopmentMcp` defaults to `false`.

Removing the configuration resource from the application model does not delete
previously provisioned Azure resources. No Azure resource or remote configuration
has been deleted by these source changes.

## Admin chat settings

Admin groups can read and update `Chat:MaxMessageLength` from the Admin page using
`GET /api/admin/settings/chat` and `PUT /api/admin/settings/chat`. Both endpoints
require the same AgentAdmin authorization policy as agent management. Writes
create/update only the row for the active environment and preserve shared defaults
and other environments. Values must be whole numbers from 64 through 100000.
Updates are last-write-wins; concurrent application-setting edits do not use the
agent-definition version mechanism.

`GET /api/text/config` and both text-send endpoints read the effective database
limit per request. A change applies to new requests immediately across API
instances, with no restart or cache invalidation. In-flight model responses are
not affected. The browser refreshes its limit after a successful Admin save,
a notification from another same-origin tab, and when focus/visibility returns.
Other devices refresh when they regain focus; no server push is provided. Existing
drafts are retained and cannot be sent if longer than the current limit. The
limit applies to Work and Personal text messages, excluding attachment contents.

Agent cards in Admin are grouped by Work, Personal and Shared routing. Changing
a specialist's mode moves its card to the appropriate group after save and return
to the list. Chat settings and agent edits both participate in unsaved-change and
saving navigation guards.

Proposed verification (requires approval): build the solution/frontend; confirm
non-admin requests to both Admin settings endpoints are rejected; confirm invalid
limits are rejected; save a limit and send messages at/over it through both text
endpoints; verify environment isolation, persistence after restart, composer
refresh, draft preservation, and agent regrouping after a mode change.

## Microsoft Graph group selector

Agent Admin uses a React Spectrum ComboBox to search Microsoft Graph v1.0 security
groups. The web Entra application declares delegated `GroupMember.Read.All`
alongside the existing `User.Read` permission.
The permission is declared with its explicit delegated ID
`bc024368-1153-4739-b217-4326f2e966d0`, since the installed Aspire package's
built-in Microsoft Graph catalog does not include that name. MSAL continues to
request `GroupMember.Read.All` by scope name. Group metadata tokens are requested
only while using the group selector; ordinary profile/sign-in flows keep their
existing scopes. This permission also permits reading group membership; the selector never calls membership endpoints and does not request group-writing permissions.

A tenant administrator must grant consent to the new delegated permission after
updating the web app registration through Aspire. Declaration in the resource
model is not evidence that consent has been granted. The selector offers an
explicit Connect directory action using an MSAL popup, preserving the unsaved
agent form. Denied consent, HTTP 403, throttling, and network errors are shown
with recovery actions. Graph tokens stay in the existing MSAL token cache and are
never sent to the workspace API as API tokens.

Search starts after two characters with a 300 ms debounce. Requests use the
fixed Graph `/groups` endpoint, `securityEnabled eq true`, escaped OData literals,
`$select`, `$top=20`, `$count=true`, and `ConsistencyLevel: eventual`. Additional
matches require refining the query. Duplicate selections are excluded and the
existing maximum of 100 groups is retained. The Spectrum combobox provides
keyboard navigation; selected groups have accessible removal actions.

Names of already-saved groups are resolved in bounded batches. Unresolved,
deleted or inaccessible IDs remain selected until explicitly removed. Names and
results are transient UI metadata; persistence and access enforcement still use
only group object IDs. This UI enhancement does not change server-side group
claim checks or implement group-overage resolution. The directory lookup uses
the signed-in administrator's delegated Graph token directly, matching profile
Graph access; the existing AgentAdmin policy still protects agent configuration
writes.

References: [List groups](https://learn.microsoft.com/en-us/graph/api/group-list?view=graph-rest-1.0)
and [Graph permissions](https://learn.microsoft.com/en-us/graph/permissions-reference#groupmemberreadall).

Proposed verification (requires approval): build the AppHost and frontend; verify
consent, keyboard navigation, delayed/out-of-order responses, duplicate names,
duplicate IDs, group-name resolution, missing groups, 403/429 responses, removal,
the 100-group limit, and save/reopen while preserving existing access rules.

### Diagnosing Graph consent and 403 errors

Read-only diagnostics in the development tenant confirmed that a token with
`Group.ReadBasic.All` and tenant-wide consent could read group names, but returned
`securityEnabled: null` and HTTP 403 when filtering on `securityEnabled`. Missing
consent was therefore not the cause of those responses. The selector now requests
`GroupMember.Read.All` to read security group properties. Existing consent for
`Group.ReadBasic.All` does not grant this replacement permission. No grant is
changed automatically, and the new scope still needs tenant administrator consent.

`WithApiPermissions` declares requested access; it does not grant tenant admin
consent. A suitably privileged tenant administrator must grant consent on the
web application registration (the MSAL client), under API permissions. The
workspace administrator security group does not confer an Entra administrative
role. Confirm GroupMember.Read.All is shown as a delegated permission and is
consented for the intended tenant. Reconnect the directory after granting consent.

Group reads retry once with a freshly acquired token after HTTP 401/403. A
remaining 403 displays Graph's sanitized error code and request ID so consent
failure is not inferred from every forbidden response. The UI does not expose
access tokens or log the full Graph error payload. Tenant access policies can
still deny a call with consent in place; diagnose that using the returned code
and request ID. No additional directory permissions or consent grants are made
automatically by this change.
