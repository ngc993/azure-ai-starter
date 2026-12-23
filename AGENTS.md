# Mandatory development workflow

The following rules are mandatory for all agents.

1. Start from the updated `dev` branch and create a dedicated branch with a descriptive name prefixed with `feat/`, `fix/`, or `refactor/`. Do not modify `dev` or `main` directly.
2. Implement the changes, then provide a short summary and useful information for testing them. Explain how the user can observe and verify the change.
3. Propose tests, describing their purpose and commands. Wait for explicit approval before writing, modifying, or running tests, test suites, or any other manual or automated checks; implementation approval does not authorize tests. If authorized, run them and report the results.
4. Wait for separate explicit approval before merging the branch into `dev`; stop if approval is not given. Address change requests on the same branch and submit them for approval again.
5. After any merge into `dev`, end the agent's work. The user manually creates the pull request from `dev` to `main`; agents must not create, approve, or merge it.
6. Use only one worktree at a time. Perform branch operations in the current worktree and do not create additional worktrees. Preserve existing worktrees and their changes; ask before removing a worktree.

Silence is not approval; each authorization applies only to its specific operation and change. Do not bypass these approval steps through scripts, automation, or other agents. Update or remove conflicting operational instructions in `AGENTS.md` while preserving instructions that do not conflict.

Write repository content, including code comments, documentation, configuration placeholders, and user-facing text, in English.

## Solution overview

- The solution is `AI.Enterprise.slnx`; consult it for the projects actually present on the current branch. Before starting, check `git status` and any worktrees: the user may have uncommitted changes that must be preserved.
- `AI.Enterprise.AppHost/AppHost.cs` orchestrates Aspire resources. Start here to add services and configure addresses, dependencies, and environment variables. `aspire.config.json` identifies the AppHost project.
- `AI.Enterprise.Secrets.Initializer` preserves existing Key Vault `admin-group-id` versions and creates a missing secret from the Aspire secret parameter. It runs after the database migrator; Text API waits for completion. Its production identity has Secrets Officer separately from runtime Secrets User. Do not log or persist the bootstrap value in repository content or PostgreSQL.
- `AI.Enterprise.Core` contains shared logic; avoid coupling it to hosting or the user interface.
- Account preferences use the `user_preferences` PostgreSQL table through Dapper. API ownership comes only from validated `tid` and `oid` claims. The authenticated web preferences provider loads before App mounts; do not restore account preferences from shared browser keys or accept user IDs in preference requests.
- `AI.Enterprise.Agents` organizes agents, middleware, MCP tools, and persistence in separate folders. Agent definitions are stored in PostgreSQL through Dapper and cached in Redis; the DbUp migrator seeds missing defaults. The agent connects to MCP only when it invokes a tool.
- `AI.Enterprise.Database` owns PostgreSQL access through Dapper/Npgsql and embedded DbUp migrations. `AI.Enterprise.Database.Migrator` runs them once and exits. Aspire exposes the physical `ai_enterprise` database as `agentdb`; the Text API waits for successful migration completion. Schema changes belong in new SQL migration scripts, never in API startup or repositories. There is no legacy data import.
- `AI.Enterprise.TextApi` and `AI.Enterprise.VoiceApi` are independent ASP.NET Core APIs; their respective `Program.cs` files compose services, middleware and endpoint registration. Text API route handlers live in `Endpoints/`, storage adapters in `Storage/`, identity helpers in `Security/` and chat configuration in `Settings/`. Voice API WebSocket handlers live in `Endpoints/`, the relay in `Realtime/` and telemetry in `Diagnostics/`. See each project's `README.md`. The Voice API exposes a WebSocket relay for realtime audio events; the web client captures and plays audio.
- `AI.Enterprise.ServiceDefaults/Extensions.cs` contains shared Aspire configuration: telemetry, service discovery, resilience, and health checks.
- `AI.Enterprise.Web` is the React, TypeScript, and Vite frontend. `src/App.tsx` contains the persistent workspace shell; `src/routing/` defines browser routes, page components and shared outlet context. Keep voice mounted across page navigation and protect unsaved administration edits through the router blocker. `vite.config.ts` configures the development proxy. `package.json` and `package-lock.json` manage npm dependencies.
- `AI.Enterprise.Toolbox` owns the shared ToolRegistry and IToolExecutor for Text and Voice, including validation, policy, MCP lifecycle, Foundry providers and tool telemetry. Per-agent `AllowedMcpTools` selections are stored in the existing definition JSON and enforced at registration and execution; null preserves legacy access and an empty array permits no MCP tools. See `AI.Enterprise.Toolbox/README.md`. AgentRunner and RealtimeBridge must not contain tool-specific execution branches.
- `AI.Enterprise.McpServerWork` exposes work tools at `/mcp`, including `get_utc_time`. `AI.Enterprise.McpServerPersonal` exposes personal tools at `/mcp`, including `get_daily_wellbeing_tip`. The APIs call MCP tools only when needed. Always check the actual state on the current branch.

## Flow and configuration

- In development, React calls `/api/text` and `/api/voice` through the Vite proxy. The AppHost provides `TEXT_API_URL` and `VOICE_API_URL`; without them Vite uses `http://localhost:5261` and `http://localhost:5063`, respectively. These fallback addresses require the APIs to be started separately.
- The AppHost passes service endpoints and references to the Text API. Its router answers greetings locally and routes other requests to an enabled specialist in the current mode. Agent definitions are stored in PostgreSQL and cached in Redis; edits through the Text API invalidate the cache. The Voice API uses its own realtime and mode-specific tool configuration. MCP is contacted only for tool calls. Real model calls require Azure credentials and resources and may incur costs.
- The AppHost configures a separate `voice-realtime` deployment for `gpt-realtime-2.1-mini`. The Voice API relays Realtime API events over `/api/voice/realtime`; see `AI.Enterprise.VoiceApi/REALTIME.md` for the protocol and access requirements.
- Realtime voice sessions use allowlisted tools independently of the specialist router: `get_utc_time` in work mode and `get_daily_wellbeing_tip` and configured web search in personal mode. The Voice API emits realtime session telemetry through `AI.Enterprise.VoiceApi.Realtime`; shared tool telemetry uses `AI.Enterprise.Toolbox`. Direct MCP is the default in Development and Production. Development tunnels and Foundry MCP toolboxes require explicit `Toolbox:UseDevelopmentMcp=true`, disabled by default.
- Appsettings contain demo and bootstrap values. Application settings use PostgreSQL, with secrets retrieved separately from Key Vault; see `AI.Enterprise.AppHost/CONFIGURATION.md` for bootstrap, precedence, migration, and current limitations. Aspire generates service connection details.
- `Directory.Build.props` contains shared settings, including the .NET target and treating warnings as errors. NuGet versions are centrally managed in `Directory.Packages.props`: add versions there and use versionless `PackageReference` entries in projects.
- `.github/dependabot.yml` and `.github/workflows/` contain dependency update and automation settings. Check their contents on the current branch before relying on triggers or destinations; uncommitted local changes may not be included in the working branch.
- If frontend publishing files are present, `Dockerfile` and `nginx.conf.template` serve the React build and forward API requests in the container. The Vite proxy is for development, not publishing.

## Reference commands

Run commands from the repository root unless otherwise specified. Before starting processes, check whether the app is already running: on Windows, active processes can lock DLLs or files in `node_modules`. Do not stop the user's processes without authorization.

- Start locally with Aspire: `dotnet run --project AI.Enterprise.AppHost --launch-profile https`.
- Standalone frontend: in `AI.Enterprise.Web`, use `npm ci` followed by `npm run dev`. The proxy requires the APIs to be reachable at the configured addresses.
- .NET build: `dotnet build AI.Enterprise.slnx`, or `dotnet build AI.Enterprise.AppHost/AI.Enterprise.AppHost.csproj` for the AppHost and its dependencies.
- Frontend: in `AI.Enterprise.Web`, `npm run build` compiles TypeScript and generates `dist`; `npm run lint` runs oxlint.
- To verify the flow, propose starting Aspire and using the voice conversation and text playground on the React page. The commands listed here are references, not authorization to run them.
