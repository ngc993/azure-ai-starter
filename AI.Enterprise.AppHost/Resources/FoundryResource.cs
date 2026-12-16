using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Foundry;
using Aspire.Hosting.Azure;
using Azure.Provisioning.CognitiveServices;

namespace AI.Enterprise.AppHost.Resources;

internal static class FoundryResources
{
    public static IResourceBuilder<FoundryResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddFoundry("foundry").ConfigureInfrastructure(infrastructure =>
        {
            var account = infrastructure.GetProvisionableResources().OfType<CognitiveServicesAccount>().Single();
            account.Sku = new CognitiveServicesSku { Name = ResourceSkus.Read(builder, "Foundry", "S0") };
        });

    public static IResourceBuilder<AzureCognitiveServicesProjectResource> AddProject(IResourceBuilder<FoundryResource> foundry) =>
        foundry.AddProject("ai-enterprise");

    public static IResourceBuilder<FoundryDeploymentResource> AddChatModel(IResourceBuilder<AzureCognitiveServicesProjectResource> project, string deployment, string sku) =>
        project.AddModelDeployment(deployment, FoundryModel.OpenAI.Gpt61Terra).WithProperties(model => model.SkuName = sku);

    public static IResourceBuilder<FoundryDeploymentResource> AddRealtimeModel(IResourceBuilder<AzureCognitiveServicesProjectResource> project, string sku) =>
        project.AddModelDeployment("voice-realtime", "gpt-realtime-2.1-mini", "2026-07-07", "OpenAI")
            .WithProperties(deployment => deployment.SkuName = sku);

    public static IResourceBuilder<FoundryDeploymentResource> AddTranscriptionModel(IResourceBuilder<AzureCognitiveServicesProjectResource> project, string sku) =>
        project.AddModelDeployment("mai-transcribe-2-streaming", "MAI-Transcribe-2-Streaming", "2026-08-06", "Microsoft")
            .WithProperties(deployment => deployment.SkuName = sku);
}
