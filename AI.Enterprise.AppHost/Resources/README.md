# Aspire resources

Each resource file defines how a service or infrastructure component is added
to the distributed application. `AppHost.cs` composes those resources, connects
shared configuration, and assigns the production identity and roles.

`SecretsInitializerResource` starts the Key Vault bootstrap job after database
migration and before Text API. It supplies the `admin-group-id` secret parameter
only to the initializer and provisions its separate production identity. See
`../../AI.Enterprise.Secrets.Initializer/README.md` for create-if-absent behavior
and production job ordering.

`DatabaseResource` exposes the physical `ai_enterprise` PostgreSQL database as
`agentdb`. `DatabaseMigratorResource` starts the one-shot DbUp migrator before the
Text API. For Azure Container Apps it publishes as a manual job; release tooling
must run the job and await success before rolling out the API. See
`../../AI.Enterprise.Database/README.md` for migration policy and first setup.

`IdentityResources` defines the Entra applications and their SPA
redirects. Foundry model deployments are grouped with their parent project.

Application-owned MCP calls use direct service endpoints in Development and
Production. The Work and Personal MCP projects have no database, migrator,
Key Vault, Foundry model or Azure credential dependencies. They retain service
discovery, health checks and OpenTelemetry through ServiceDefaults. Their
canonical MCP route is `/mcp`.

The personal Foundry Toolbox supplies managed web search in both environments.
Azure Dev Tunnels and development MCP toolboxes are created only when
`Toolbox:UseDevelopmentMcp=true` is explicitly configured for a local Development
run. This enables the legacy root MCP route only for the installed Aspire
Foundry endpoint overload. The current anonymous tunnel ports are permitted only
for the non-sensitive demonstration tools. Never add private capabilities to
these tunneled servers.

`Toolbox:ReuseExistingDevelopmentToolboxes=true` remains an optional workaround
for the installed Aspire readiness probe's MCP name separator mismatch. It is
disabled by default. Existing development toolbox versions must reference the
current tunnel URLs. Runtime approval and endpoint validation remain mandatory.
See `../../AI.Enterprise.Toolbox/README.md` for the shared execution path,
configuration, lifecycle, policy, telemetry and Entra hardening boundaries.
Keep resource names, connection names, dependencies, and deployment settings
stable when moving or changing definitions. See `../CONFIGURATION.md` for the
application configuration and deployment setup.
