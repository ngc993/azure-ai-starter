using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Foundry;

namespace AI.Enterprise.AppHost.Resources;

internal static class WorkMcpResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<AzureCognitiveServicesProjectResource> project, IResourceBuilder<FoundryDeploymentResource> model) =>
        builder.AddDotnetProject("ai-enterprise-mcpserver-work", "../AI.Enterprise.McpServerWork/AI.Enterprise.McpServerWork.csproj")
            .WithReference(project).WithReference(model);
}
