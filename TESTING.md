# Regression tests

The .NET tests exercise shared access control, mode-specific agent and tool
eligibility, preference validation, attachment content validation, message limits,
and the boundary between database application settings and identity/credentials.
Vitest tests exercise Graph query escaping, security-group filtering, null
properties, bounded token refresh, throttling, cancellation, saved-ID resolution,
and the delegated scope requested by MSAL. Network and identity providers are
mocked; these tests do not contact Azure, provision resources, or change consent.

```powershell
dotnet test AI.Enterprise.Tests/AI.Enterprise.Tests.csproj --configuration Release
dotnet build AI.Enterprise.AppHost/AI.Enterprise.AppHost.csproj --configuration Release
Set-Location AI.Enterprise.Web
npm ci
npm test
npm run build
```

These unit tests do not establish PostgreSQL migration correctness or tenant
integration. Before deployment, separately authorize integration checks against
a disposable PostgreSQL database: apply DbUp twice, preserve customized defaults,
exercise optimistic updates, and verify preference isolation across users and
tenants, partial updates, and restart persistence. Real Graph verification needs
provisioning the web application's delegated `GroupMember.Read.All`, tenant admin
consent, and reconnecting the directory in the Admin group selector. Verify that
search by name/ID returns security groups and that selections survive save/reopen.

Follow the approval requirements in `AGENTS.md` before running checks. Creating
tests does not authorize running them or starting services. No test requires
the AppHost, Docker, an Azure login, or a live database.
