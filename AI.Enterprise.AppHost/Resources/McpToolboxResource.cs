using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Foundry;

namespace AI.Enterprise.AppHost.Resources;

internal static class McpToolboxResource
{
    private static FoundryToolboxMcpToolOptions ReadOnlyTools() => new()
    {
        ApprovalPolicy = new() { Global = FoundryToolboxMcpGlobalApprovalMode.Never }
    };

    public static IResourceBuilder<FoundryToolboxResource> AddWork(
        IResourceBuilder<AzureCognitiveServicesProjectResource> project, EndpointReference endpoint) =>
        project.AddToolbox("work-toolbox-dev")
            .WithDescription("Work tools for development.")
            .WithMcpTool("work", endpoint, ReadOnlyTools());

    public static void AddPersonal(IResourceBuilder<FoundryToolboxResource> toolbox, EndpointReference endpoint) =>
        toolbox.WithMcpTool("personal", endpoint, ReadOnlyTools());
}
