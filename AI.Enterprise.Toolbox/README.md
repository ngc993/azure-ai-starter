# Shared tool execution

`AI.Enterprise.Toolbox` owns the tool registry, execution policy, MCP transport and
Foundry provider used by both APIs. The application still has separate Work and
Personal MCP servers. There is no gateway, new service, Redis metadata cache or
database schema change.

## Project layout

- `Contracts/`: `IToolExecutor`, `ToolContext` and `ToolResult`, shared by Text and Voice adapters.
- `Catalog/`: tool definitions, provider identifiers and the registry of supported functionalities.
- `Execution/`: the shared executor and argument validation.
- `Providers/`: MCP client lifecycle and the Foundry tool provider.
- `DependencyInjection/`: shared service registration and HTTP client configuration.
- `Diagnostics/`: tool activity sources, counters and duration measurements.

Source files retain the `AI.Enterprise.Toolbox` namespace, following the shared
library convention used by Core. Folder organization does not change consumer
imports or the public API. The SDK project includes these folders automatically;
no explicit source-file entries are required in the project file.

## Registry and adapters

`ToolRegistry` defines each application tool's name, description, JSON argument
schema, provider, allowed modes, timeout and approval requirements. The registry
also records remote names, argument mappings and explicit eligibility for the
optional demonstration tunnels.

| Application tool | Modes | Default provider | Default timeout |
| --- | --- | --- | --- |
| `get_utc_time` | Work | Direct Work MCP | 15 seconds |
| `get_daily_wellbeing_tip` | Personal | Direct Personal MCP | 15 seconds |
| `search_web` | Personal | Foundry Toolbox `web_search` | 45 seconds |

Text builds `AIFunction` instances with the registry's schemas; Voice builds
Realtime function definitions from the same entries. Neither adapter discovers or
executes MCP tools. Text retains agent-level `UseMcpTools`: disabling it removes
MCP tools but preserves Personal web search. Voice uses independent
`Voice:Tools:<application-tool-name>:Enabled` flags (default `true`), never agent
settings. Voice omits a direct MCP tool when its server URL is absent.

### Per-agent MCP functionalities

In Admin, open a specialist, select the Tools tab, enable MCP tools and select its available
functionalities before saving. The checklist is loaded from the local shared
registry through the AgentAdmin-protected `GET /api/agents/mcp-tools` endpoint;
opening it does not initialize MCP clients or discover remote tools. Only
supported, mode-appropriate MCP tools without an approval-workflow requirement
are offered. Select all and clear-selection actions are available, with loading,
retry and unavailable-selection feedback.

`AgentDefinition.AllowedMcpTools` stores the selected application tool names in
the existing PostgreSQL definition JSON. No database schema migration is required.
Updates use the existing optimistic concurrency and Redis invalidation flow.
Unknown, duplicate, other-mode and non-MCP names are rejected during saving.
Routers cannot enable MCP or receive an MCP selection. When a request omits the
selection or sends null, an existing explicit selection is preserved; omission
cannot reset a restricted agent to unrestricted access.

For existing definitions, null retains the previous mode-wide MCP behavior.
An explicit empty array permits no MCP functionalities, even when the MCP toggle
is enabled. Saving an enabled agent in the new Admin interface records the
displayed list explicitly, so later registry additions are not automatically
granted to that saved selection. Disabling MCP retains the selection for later
re-enabling. Changing conversation mode in Admin clears the selection, requiring
the administrator to choose functionalities in the new mode.

The Text adapter takes an immutable snapshot of the selected names in its
server-created `ToolContext`. The same restriction filters model function
definitions and is checked again by the shared executor on invocation. It never
replaces `ToolPolicy` or approval checks. Selection changes apply to subsequent
agent executions; they do not alter an already-running invocation. Personal
Foundry web search and independent realtime Voice permissions are unaffected.

`ToolContext` is created by the server, not by the model. The executor checks
`ToolPolicy`, registry mode permissions, channel permissions, `UseMcpTools`, per-agent MCP selections and
approval requirements on every call. Model instructions and advertised function
lists are not authorization boundaries. Unknown tools, invalid modes, disabled
tools and approval-required tools fail closed. There is no interactive approval
workflow; such tools cannot execute automatically.

The argument validator implements the object/string JSON Schema subset used by
the registered tools: required fields, known fields only, duplicate rejection,
string length and patterns. Unsupported types fail closed. More complex tools
must extend this validator or introduce an appropriate schema validator; do not
silently skip constraints. Tool arguments are limited to 16 KiB, and web queries
to 2,000 characters with at least one non-whitespace character.

To support another tool, add its definition and explicit `ToolPolicy` permission
(and implement its provider/server capability where necessary). No changes to
`AgentRunner` or `RealtimeBridge` are required. Remote discovery never adds model
functions or authorization permissions automatically.

## Connections, cancellation and configuration

`WORK_MCP_URL` and `PERSONAL_MCP_URL` accept the server base URL or the canonical
`/mcp` endpoint. The transport appends `/mcp` only when needed. URLs must be
absolute HTTP(S), without user information, query strings or fragments. They are
trusted deployment inputs; no endpoint is accepted from model arguments.
Aspire supplies the endpoints and service references in both Development and
Production. The two MCP projects need only the official MCP server SDK and
ServiceDefaults; they do not consume PostgreSQL, application configuration,
Key Vault, Foundry models or Azure credentials.

The MCP client initializes only when a permitted tool actually runs. Each
invocation creates and disposes its own MCP client and transport, avoiding any
shared user- or tenant-authenticated session. The installed MCP SDK negotiates
the stateless 2026-07-28 protocol through `server/discover`, with automatic fallback
to the initialize handshake and isolated sessions for older servers. Both paths
are covered by the targeted tests. `IHttpClientFactory` pools HTTP
connections; cookies and automatic redirects are disabled. The named tool HTTP
client removes Aspire's default resilience handlers, so JSON-RPC requests are not
blindly retried. The installed resilience SDK marks handler removal as experimental;
`EXTEXP0001` is suppressed only on that SDK call, with an integration test proving
that a transient MCP POST failure is not retried. There are no application invocation retries. Caller cancellation
propagates; a separate per-tool timeout covers authentication, initialization,
discovery where needed, and execution. Timeouts produce the same safe error
result in both channels.

Override timeout seconds with `Tools:Timeouts:<application-tool-name>` (1–300).
For example, `Tools__Timeouts__search_web=60`. AppHost forwards its `Tools` section
to both APIs and its `Voice:Tools` section only to Voice. Set
`Voice__Tools__search_web__Enabled=false` to disable Voice search without changing
Text or specialist settings.

Foundry web search continues to use `PERSONAL_TOOLBOX_URI`,
`PERSONAL_TOOLBOX_AUTHORIZATIONSCOPE` and `PERSONAL_TOOLBOX_FOUNDRYFEATURES` supplied
by Aspire. HTTPS and authorization are mandatory. The shared provider obtains a
fresh application token for each invocation through the existing credential.
It maps application arguments to provider arguments using registry metadata and
retains the complete MCP result envelope, including structured content,
annotations and citations. Both adapters send that normalized envelope to their
model. Provider error payloads are replaced with a safe generic message; raw
exception details never reach the model.

Direct application MCP calls need no `tools/list` discovery because the local registry is the
allowlist. Managed Foundry tool metadata is cached in memory for 30 seconds,
bounded to 32 entries with one current configuration per application tool. Only
the exact registered remote name is retained. The cache includes endpoint, scope,
features and remote-name identity, and contains neither tokens nor results.
`Tools:MetadataCacheSeconds` accepts 0–300; set 0 when policy changes must take
effect without a metadata cache interval. Approval and endpoint metadata for
optional Foundry MCP integrations are always refreshed per invocation.

## Optional development Foundry MCP integration

The default is `Toolbox:UseDevelopmentMcp=false` in AppHost. Direct MCP is the
same default path in Development and Production. Enabling this flag is allowed
only for local Development runs; it explicitly opts into Azure Dev Tunnels and
separate Work/Personal development Foundry Toolboxes. The personal development
toolbox also supplies managed web search. Runtime variables use the existing
`WORK_TOOLBOX_DEV_*` and `PERSONAL_TOOLBOX_DEV_*` connection keys in this mode.

The installed Aspire Foundry endpoint overload uses the tunnel root, so AppHost
also enables `Mcp:EnableLegacyRootEndpoint` on the two demonstration servers only
for this integration. Otherwise `/mcp` is their sole MCP endpoint. The root route
is a compatibility alias, not a second default endpoint. Before invocation, the
Foundry provider requires explicit `require_approval=never` metadata for the
selected MCP tool and an exact `server_url` match with the configured HTTPS
development tunnel. Missing policies, approval workflows and endpoint mismatches
are rejected. Web search retains its existing behavior: an absent approval
metadata field is accepted, but a present policy must be `never`.

Only the current non-sensitive demo MCP tools are marked eligible for these
anonymous tunnels. Do not add sensitive tools to an anonymously tunneled server.
Disable this integration before adding private capabilities; use authenticated
network access as part of the hardening phase described below.

The optional `Toolbox:ReuseExistingDevelopmentToolboxes=true` workaround remains
available for installations affected by Aspire's MCP tool-name readiness probe.
It is no longer enabled by default. Existing `work-toolbox-dev` and
`personal-toolbox-dev` versions must already reference the current tunnel URLs;
this setting does not reconcile them. After a URL change, update those definitions
or disable the workaround to reconcile. Runtime approval and URL checks still
apply in either case.

## Telemetry and authentication boundaries

ServiceDefaults exports the `AI.Enterprise.Toolbox` activity source and meter
through the existing Aspire OpenTelemetry pipeline. `tool.execute` spans and
`tool.invocations`, `tool.execution.duration`, `tool.errors`, `tool.timeouts` and
`tool.authorization_failures` measurements carry tool name, provider, mode,
channel and outcome. Unknown names/modes/channels use a fixed `unknown` label to
avoid unbounded model-supplied metric dimensions. Cancellation is distinguished
from failure. Voice session telemetry remains in
`AI.Enterprise.VoiceApi.Realtime`; tool telemetry is shared across both APIs.

Custom telemetry and logs contain no access tokens, arguments, private tool
results, audio, transcripts or configuration secrets. Keep SDK content capture
disabled, as in the existing application configuration.

The MCP servers currently have no Entra authentication or application-level tool
authorization. Direct service connections are not proof of caller identity.
Voice realtime and transcription WebSockets also currently have no application
JWT validation or origin restriction. This refactor preserves those contracts;
`ToolPolicy` is a mode/tool execution boundary, not user authentication. Protect
these services at the hosting/network boundary in the meantime.

A separate Entra hardening phase must configure API audiences, issuer/tenant
validation, delegated scopes or application roles for MCP, authorize callers per
tool, and require HTTPS on exposed endpoints. It must authenticate both Voice
WebSockets, validate allowed origins and tenant/user identity, and enforce
resource/cost limits before opening upstream sessions. Choose service credentials
or an explicit on-behalf-of flow for downstream MCP access. If delegated sessions
or metadata are ever cached, partition them by validated tenant and subject and
never share bearer tokens or authenticated state. Anonymous development tunnels
must be removed or replaced before private MCP capabilities are exposed.

## Validation

After explicit user approval, all 153 .NET cases and 30 frontend cases passed.
The .NET suite includes the original 58 cases, 69 shared-tool cases, and 26 cases
for per-agent MCP selections, persistence and attachment-request input. Frontend
coverage includes tab navigation, drafts, validation across hidden panels, MCP
selection and accepted-attachment interruption feedback. The full solution build
and frontend lint also completed successfully; lint still reports warnings in
pre-existing React code. The backend cases exercise the actual MCP SDK using in-memory HTTP and WebSocket peers. They cover mode and
channel isolation, agent MCP permissions, independent Voice flags, schema errors,
exact remote tool selection, endpoint validation, approval policy changes, result
and citation preservation, metadata caching/expiration, caller cancellation,
timeouts, per-invocation disposal, protocol fallback/stateless operation, retry
exclusion and telemetry dimensions/content protection.

Reproduce the automated checks with:

- `dotnet build AI.Enterprise.slnx`: SDK/API and solution compatibility, including the frontend.
- `dotnet run --project AI.Enterprise.Tests/AI.Enterprise.Tests.csproj`: the existing xUnit executable runs all existing and targeted tests.
- In `AI.Enterprise.Web`, `npm test` and `npm run lint`: frontend regressions and lint.

When local Aspire services are already running, append `--artifacts-path .artifacts/agent-configuration` to the .NET commands to keep build outputs separate.

With the installed .NET 11 and xUnit runner, the unconfigured legacy `dotnet test`
VSTest path is unsupported. Running the test project's existing executable avoids
changing SDK/runner selection across the repository. No test framework or NuGet
version change was needed.

The solution build also reports Vite's existing advisory about large frontend
chunks; bundle splitting is outside the scope of these changes.

No live Azure, model, web search, tunnel or Aspire resource provisioning was used
by these checks. Those environment-dependent smoke tests remain separate and
require approval before being run:

- Start Aspire with the documented AppHost command and confirm that the default
  graph has no tunnels or development MCP toolboxes and the MCP servers have no
  database, migrator, Key Vault or Foundry references. Exercise time in Work and
  wellbeing/web search in Personal in Text and Voice. Model/search calls can incur
  costs. Inspect shared tool traces and metrics without content capture.
- In a separately approved development run with the opt-in flag, confirm current
  tunnel URLs and approval metadata succeed, and stale URLs or approval-required
  tools fail closed. No sensitive tools may be exposed by this exercise.
