using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Foundry;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.AppHost.Resources;

internal static class TextApiResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<PostgresDatabaseResource> database, IResourceBuilder<RedisResource> cache,
        IResourceBuilder<AzureBlobStorageResource> blobs, IResourceBuilder<AzureCognitiveServicesProjectResource> project,
        IResourceBuilder<FoundryDeploymentResource> model, IResourceBuilder<DotnetProjectResource> workMcp,
        IResourceBuilder<DotnetProjectResource> personalMcp, string deploymentName, string? tenantId)
    {
        var api = builder.AddDotnetProject("ai-enterprise-textapi", "../AI.Enterprise.TextApi/AI.Enterprise.TextApi.csproj")
            .WithReference(database).WaitFor(database)
            .WithReference(cache).WaitFor(cache)
            .WithReference(blobs).WaitFor(blobs)
            .WithReference(project).WithReference(model)
            .WithReference(workMcp).WaitFor(workMcp)
            .WithReference(personalMcp).WaitFor(personalMcp)
            .WithEnvironment("AgentDeployments__0", deploymentName)
            .WithEnvironment("Identity__RequiredScope", "access_as_user")
            .WithEnvironment("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", builder.Configuration["OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT"] ?? "false")
            .WithEnvironment("WORK_MCP_URL", workMcp.GetEndpoint("http"))
            .WithEnvironment("PERSONAL_MCP_URL", personalMcp.GetEndpoint("http"));

        var threshold = builder.Configuration["Foundry:CompactionThreshold"];
        if (!string.IsNullOrWhiteSpace(threshold)) api.WithEnvironment("Foundry__CompactionThreshold", threshold);

        foreach (var section in builder.Configuration.GetSection("Agents").GetChildren())
            foreach (var setting in section.GetChildren())
                if (setting.Value is { } value) api.WithEnvironment($"Agents__{section.Key}__{setting.Key}", value);

        if (!string.IsNullOrWhiteSpace(tenantId)) api.WithEnvironment("Foundry__TenantId", tenantId);
        return api;
    }
}
