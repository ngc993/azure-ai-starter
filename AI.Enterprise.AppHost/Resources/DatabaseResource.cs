using Aspire.Hosting.ApplicationModel;

namespace AI.Enterprise.AppHost.Resources;

internal static class DatabaseResource
{
    public static IResourceBuilder<PostgresDatabaseResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddPostgres("postgres").WithDataVolume().AddDatabase("agentdb", databaseName: "ai_enterprise");
}
