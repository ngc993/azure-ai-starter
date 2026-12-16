using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Azure.Provisioning.KeyVault;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.AppHost.Resources;

internal static class SecretsInitializerResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<AzureKeyVaultResource> vault, IResourceBuilder<PostgresDatabaseResource> database,
        IResourceBuilder<DotnetProjectResource> migrator)
    {
        var initialGroup = builder.AddParameter("admin-group-id",
            () => builder.Configuration["Parameters:admin-group-id"] ?? "", secret: true);
        return builder.AddDotnetProject("secrets-initializer", "../AI.Enterprise.Secrets.Initializer/AI.Enterprise.Secrets.Initializer.csproj")
            .WithReference(vault)
            .WithReference(database)
            .WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsOfficer)
            .WithEnvironment("DOTNET_ENVIRONMENT", builder.Environment.EnvironmentName)
            .WithEnvironment("SecretInitialization__AdminGroupId", initialGroup)
            .WaitFor(vault)
            .WaitForCompletion(migrator)
            .PublishAsAzureContainerAppJob();
    }
}
