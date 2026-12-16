using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.AppHost.Resources;

internal static class DatabaseMigratorResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<PostgresDatabaseResource> database)
    {
        var migrator = builder.AddDotnetProject("database-migrator", "../AI.Enterprise.Database.Migrator/AI.Enterprise.Database.Migrator.csproj")
            .WithReference(database)
            .WithEnvironment("DOTNET_ENVIRONMENT", builder.Environment.EnvironmentName)
            .WithEnvironment("ApplicationConfiguration__Environment", builder.Configuration["ApplicationConfiguration:Environment"] ?? builder.Environment.EnvironmentName)
            .WaitFor(database)
            .PublishAsAzureContainerAppJob();
        foreach (var root in new[] { "Chat", "Agents", "Voice", "Foundry" })
            foreach (var setting in builder.Configuration.GetSection(root).AsEnumerable())
                if (setting.Value is not null)
                    migrator.WithEnvironment("DatabaseSeed__Values__" + setting.Key.Replace(":", "__", StringComparison.Ordinal), setting.Value);
        return migrator;
    }
}
