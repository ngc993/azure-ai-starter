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

In Development, the AppHost creates an Azure Dev Tunnel with anonymous ports for
the two demonstration MCP servers, then references those endpoints from separate
work and personal Foundry Toolboxes. Do not expose sensitive tools through these
ports. Tunnels are development-only and require the Dev Tunnels CLI and sign-in.
The personal Toolbox also provides web search in published environments. In
published environments MCP calls use the existing direct service connections.

### Existing development Toolbox workaround

Some Foundry versions expose MCP tool names with `___`, while the Aspire
Foundry readiness probe expects a `.` separator. As a result, Aspire can time
out even when the Toolbox already contains the required tools. For an existing
development installation, `appsettings.Development.json` sets
`Toolbox:ReuseExistingDevelopmentToolboxes` to `true`. Aspire then validates the existing
`work-toolbox-dev` and `personal-toolbox-dev` without reconciling their tools.

Both Toolboxes must already exist and reference the current tunnel URLs. Existing
mode does not create Toolboxes, update changed URLs, or create/promote versions.
The APIs validate discovered tool names, approval policy, and the MCP server URL
against the current tunnel before invocation, and reject mismatches. If a tunnel
URL changes, update the Toolbox versions using a corrected Aspire integration or
an approved Foundry management workflow before using the affected tool.
For a new environment or after changing a tunnel URL, override the setting with
`Toolbox__ReuseExistingDevelopmentToolboxes=false` to reconcile the Toolbox
definitions. The affected Aspire readiness probe can still time out after the
versions have been created; confirm that both default versions have the expected
tools and current tunnel URLs before switching the setting back to `true`.
Remove the workaround after upgrading to an Aspire version that recognizes the
actual Foundry tool names and reconciling the development Toolboxes.

Keep resource names, connection names, dependencies, and deployment settings
stable when moving or changing definitions. See `../CONFIGURATION.md` for the
application configuration and deployment setup.
