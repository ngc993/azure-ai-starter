using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;

namespace AI.Enterprise.AppHost.Resources;

internal static class RuntimeIdentityResource
{
    public static IResourceBuilder<AzureUserAssignedIdentityResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddAzureUserAssignedIdentity("ai-enterprise-runtime-identity");
}
