# Key Vault bootstrap

Aspire runs `secrets-initializer` after Key Vault provisioning and successful
database migration. Text API waits for successful completion before reading the
administrator group secret. The initializer returns 0 when an existing secret
was preserved or a missing secret was created, and 1 on failure.

The optional Aspire secret parameter `admin-group-id` supplies the initial value.
Configure it through the AppHost's `Parameters:admin-group-id` user secret or
the deployment's secret parameter mechanism. It must be a non-empty Microsoft
Entra group object ID when `admin-group-id` is absent from Key Vault. No real
group ID is stored in repository appsettings or in PostgreSQL. The parameter is
used only by the initializer; the application continues to read the value from
Key Vault, not from parameters or the database.

The initializer checks secret-version metadata before calling SetSecret. If any
version exists, it preserves the secret without creating a new version, including
disabled or expired secrets. It never recovers or purges a soft-deleted secret;
creation conflicts fail initialization. Permission and network failures also fail
initialization, rather than being interpreted as absence. Values are not logged.

A PostgreSQL advisory transaction lock serializes the existence check and write
across application initializers sharing `agentdb`. Only lock state enters the
database. Key Vault SetSecret has no atomic create-only API: unrelated external
writers (for example the portal, or an initializer using a different database)
are not protected by this lock. Do not edit the secret externally during first
bootstrap. Later rotations and edits are preserved on subsequent application
initializations.

Development uses AzureCliCredential by default; the selected principal needs Key
Vault Secrets Officer. Set `Azure:ApplicationCredential:Source` to `VisualStudio`
to use a Visual Studio sign-in instead. Aspire declares the role on the initializer. This does not bypass the
deployment principal's need for permission to create role assignments or Azure
RBAC propagation time.

In production, when `Azure:ProvisionApplicationIdentity` is enabled, Aspire
creates a dedicated user-assigned identity for this job and grants it Secrets
Officer. The runtime identity retains Secrets User. No secret-writing role is
added to the runtime identity. AppHost publishes a manual Container Apps Job;
the release pipeline must run database-migrator, then secrets-initializer, await
success, and only then roll out Text API. Publishing alone does not run the jobs.

## Proposed verification (requires approval)

- Build the AppHost and its project references.
- Against a disposable vault, create the missing secret with a valid group ID.
- Change the value, rerun with a different seed, and confirm the value, version
  count, attributes, and tags are unchanged.
- Repeat with an expired or disabled existing secret; preserve its versions.
- Run two initializers sharing a disposable database concurrently; only one
  initial version should be created.
- Confirm missing/invalid initial input, denied access, and a soft-deleted secret
  fail without overwriting, purging, or recovering anything.

These are proposed checks, not checks that have been executed.
