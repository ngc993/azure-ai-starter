using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace AI.Enterprise.AppHost.Resources;

internal static class PersonalMcpResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddDotnetProject("ai-enterprise-mcpserver-personal", "../AI.Enterprise.McpServerPersonal/AI.Enterprise.McpServerPersonal.csproj");
}
