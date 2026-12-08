# Mandatory development workflow

The following rules are mandatory for all agents.

1. Start from the updated `dev` branch and create a dedicated branch with a descriptive name prefixed with `feat/`, `fix/`, or `refactor/`. Do not modify `dev` or `main` directly.
2. Implement the changes, then provide a short summary and useful information for testing them. Explain how the user can observe and verify the change.
3. Propose tests, describing their purpose and commands. Wait for explicit approval before writing, modifying, or running tests, test suites, or any other manual or automated checks; implementation approval does not authorize tests. If authorized, run them and report the results.
4. Wait for separate explicit approval before merging the branch into `dev`; stop if approval is not given. Address change requests on the same branch and submit them for approval again.
5. After any merge into `dev`, end the agent's work. The user manually creates the pull request from `dev` to `main`; agents must not create, approve, or merge it.

Silence is not approval; each authorization applies only to its specific operation and change. Do not bypass these approval steps through scripts, automation, or other agents. Update or remove conflicting operational instructions in `AGENTS.md` while preserving instructions that do not conflict.

Write repository content, including code comments, documentation, configuration placeholders, and user-facing text, in English.

## Solution overview

- The solution is `AI.Enterprise.slnx`; consult it for the projects actually present on the current branch. Before starting, check `git status` and any worktrees: the user may have uncommitted changes that must be preserved.
- `AI.Enterprise.AppHost/AppHost.cs` orchestrates Aspire resources. Start here to add services and configure addresses, dependencies, and environment variables. `aspire.config.json` identifies the AppHost project.
- `AI.Enterprise.Core` contains shared logic; avoid coupling it to hosting or the user interface.
- `AI.Enterprise.Agents` organizes agents, middleware, MCP tools, and PostgreSQL persistence in separate folders. `DefaultAgentOptions` supplies initial values; the shared `agentdb` database holds agent settings and routing descriptions, and `agentcache` caches them in Redis. The agent connects to MCP only when it invokes a tool.
- `AI.Enterprise.TextApi` and `AI.Enterprise.VoiceApi` are independent ASP.NET Core APIs; their respective `Program.cs` files define their endpoints. The Voice API currently accepts text and does not capture or generate audio.
- `AI.Enterprise.ServiceDefaults/Extensions.cs` contains shared Aspire configuration: telemetry, service discovery, resilience, and health checks.
- `AI.Enterprise.Web` is the React, TypeScript, and Vite frontend. `src/App.tsx` contains the page; `vite.config.ts` configures the development proxy. `package.json` and `package-lock.json` manage npm dependencies.
- `AI.Enterprise.McpServer` exposes tools at `/mcp`, including `get_utc_time`. The shared agent calls a tool only when needed. Always check the actual state on the current branch.

## Flow and configuration

- In development, React calls `/api/text` and `/api/voice` through the Vite proxy. The AppHost provides `TEXT_API_URL` and `VOICE_API_URL`; without them Vite uses `http://localhost:5261` and `http://localhost:5063`, respectively. These fallback addresses require the APIs to be started separately.
- The AppHost passes `MCP_URL`, the shared PostgreSQL database, and Redis to the APIs, together with Foundry references. React sends requests to an API's router; greetings are answered locally, and other requests are routed to an enabled specialist using its database description. If the router is disabled or returns an unknown ID, an enabled default specialist is used. Agent settings are cached in Redis and can be edited in the React Agents view through the Text API, which invalidates the shared cache after an update. MCP is contacted only for tool calls. Real model calls require Azure credentials and resources and may incur costs.
- The AppHost's `appsettings.json` contains the initial agent settings; they seed missing database records only and do not overwrite existing edits. Development infrastructure keys are listed in `appsettings.Development.json` and their local values come from the AppHost's User Secrets. Environment variables take precedence; Aspire generates and passes database and service connection details.
- `Directory.Build.props` contains shared settings, including the .NET target and treating warnings as errors. NuGet versions are centrally managed in `Directory.Packages.props`: add versions there and use versionless `PackageReference` entries in projects.
- `.github/dependabot.yml` and `.github/workflows/` contain dependency update and automation settings. Check their contents on the current branch before relying on triggers or destinations; uncommitted local changes may not be included in the working branch.
- If frontend publishing files are present, `Dockerfile` and `nginx.conf.template` serve the React build and forward API requests in the container. The Vite proxy is for development, not publishing.

## Reference commands

Run commands from the repository root unless otherwise specified. Before starting processes, check whether the app is already running: on Windows, active processes can lock DLLs or files in `node_modules`. Do not stop the user's processes without authorization.

- Start locally with Aspire: `dotnet run --project AI.Enterprise.AppHost --launch-profile https`.
- Standalone frontend: in `AI.Enterprise.Web`, use `npm ci` followed by `npm run dev`. The proxy requires the APIs to be reachable at the configured addresses.
- .NET build: `dotnet build AI.Enterprise.slnx`, or `dotnet build AI.Enterprise.AppHost/AI.Enterprise.AppHost.csproj` for the AppHost and its dependencies.
- Frontend: in `AI.Enterprise.Web`, `npm run build` compiles TypeScript and generates `dist`; `npm run lint` runs oxlint.
- To verify the flow, propose starting Aspire and using both buttons on the React page. The commands listed here are references, not authorization to run them.
