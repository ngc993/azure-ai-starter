using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.JavaScript;

namespace AI.Enterprise.AppHost.Resources;

internal static class WebResource
{
    public static IResourceBuilder<ViteAppResource> Add(IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> textApi, IResourceBuilder<DotnetProjectResource> voiceApi) =>
        builder.AddViteApp("ai-enterprise-web", "../AI.Enterprise.Web")
            .WithEnvironment("TEXT_API_URL", textApi.GetEndpoint("http"))
            .WithEnvironment("VOICE_API_URL", voiceApi.GetEndpoint("http"))
            .WithExternalHttpEndpoints()
            .WithUrlForEndpoint("http", url =>
            {
                if (builder.ExecutionContext.IsRunMode)
                    url.Url = new UriBuilder(url.Url) { Host = "localhost" }.Uri.ToString();
            })
            .PublishAsDockerFile();
}
