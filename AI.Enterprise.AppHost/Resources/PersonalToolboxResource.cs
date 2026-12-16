using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Foundry;

namespace AI.Enterprise.AppHost.Resources;

internal static class PersonalToolboxResource
{
    public static IResourceBuilder<FoundryToolboxResource> Add(IResourceBuilder<AzureCognitiveServicesProjectResource> project, bool development) =>
        project.AddToolbox(development ? "personal-toolbox-dev" : "personal-toolbox")
            .WithDescription("Public web search for personal conversations.")
            .WithWebSearchTool("web_search", "Search the public web for current information.");
}
