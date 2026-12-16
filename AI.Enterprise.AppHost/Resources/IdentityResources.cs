using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.EntraId.Provisioning;
using Aspire.Hosting.JavaScript;

namespace AI.Enterprise.AppHost.Resources;

internal static class IdentityResources
{
    public static IResourceBuilder<EntraIdApplicationResource> AddApi(IDistributedApplicationBuilder builder) =>
        builder.AddEntraIdApplication("agent-api-identity")
            .WithScope("access_as_user", "Access the workspace API as the signed-in user")
            .ConfigureInfrastructure(infrastructure =>
            {
                foreach (var application in infrastructure.GetProvisionableResources().OfType<MicrosoftGraphApplication>())
                {
                    application.GroupMembershipClaims = "SecurityGroup";
                    application.RequestedAccessTokenVersion = 2;
                }
            });

    public static IResourceBuilder<EntraIdApplicationResource> AddWeb(IDistributedApplicationBuilder builder,
        IResourceBuilder<EntraIdApplicationResource> api) =>
        builder.AddEntraIdApplication("web-identity")
            .WithApiPermissions(api, "access_as_user")
            .WithApiPermissions(EntraIdApi.MicrosoftGraph,
                EntraIdApiPermission.Delegated("User.Read"),
                // This scope is absent from Aspire's built-in Graph catalog.
                // Delegated ID: https://learn.microsoft.com/graph/permissions-reference#groupmemberreadall
                EntraIdApiPermission.Delegated("GroupMember.Read.All", new Guid("bc024368-1153-4739-b217-4326f2e966d0")));

    public static void ConfigureRedirects(IResourceBuilder<EntraIdApplicationResource> identity,
        IResourceBuilder<ViteAppResource> web) =>
        identity.WithRedirectUris(web.GetEndpoint("http"), "/redirect.html", "/")
            .ConfigureInfrastructure(infrastructure =>
            {
                var application = infrastructure.GetProvisionableResources().OfType<MicrosoftGraphApplication>()
                    .Single(resource => resource.BicepIdentifier == "application");
                application.SpaRedirectUris = application.RedirectUris;
                application.RedirectUris = [];
            });
}
