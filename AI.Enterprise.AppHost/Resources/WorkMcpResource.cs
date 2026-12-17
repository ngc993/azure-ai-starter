using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace AI.Enterprise.AppHost.Resources;

internal static class WorkMcpResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddDotnetProject("ai-enterprise-mcpserver-work", "../AI.Enterprise.McpServerWork/AI.Enterprise.McpServerWork.csproj");
}
