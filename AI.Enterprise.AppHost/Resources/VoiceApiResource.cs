using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Foundry;

namespace AI.Enterprise.AppHost.Resources;

internal static class VoiceApiResource
{
    public static IResourceBuilder<DotnetProjectResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<AzureCognitiveServicesProjectResource> project, IResourceBuilder<FoundryDeploymentResource> model,
        IResourceBuilder<FoundryDeploymentResource> realtime, IResourceBuilder<FoundryDeploymentResource> transcription,
        IResourceBuilder<DotnetProjectResource> workMcp, IResourceBuilder<DotnetProjectResource> personalMcp, string deployment) =>
        builder.AddDotnetProject("ai-enterprise-voiceapi", "../AI.Enterprise.VoiceApi/AI.Enterprise.VoiceApi.csproj")
            .WithReference(project).WithReference(model).WaitFor(model)
            .WithEnvironment("Foundry__SearchDeployment", deployment)
            .WithReference(realtime).WaitFor(realtime)
            .WithReference(transcription).WaitFor(transcription)
            .WithEnvironment("WORK_MCP_URL", workMcp.GetEndpoint("http"))
            .WithEnvironment("PERSONAL_MCP_URL", personalMcp.GetEndpoint("http"));
}
