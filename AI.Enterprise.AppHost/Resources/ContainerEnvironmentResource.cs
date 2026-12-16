namespace AI.Enterprise.AppHost.Resources;

internal static class ContainerEnvironmentResource
{
    public static void Add(IDistributedApplicationBuilder builder) => builder.AddAzureContainerAppEnvironment("azure");
}
