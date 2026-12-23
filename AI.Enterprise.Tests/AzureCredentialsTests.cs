using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AI.Enterprise.Tests;

public sealed class AzureCredentialsTests
{
    [Theory]
    [InlineData("VisualStudio")]
    [InlineData(" visualstudio ")]
    public void VisualStudioSourceSelectsAndRegistersCredential(string source)
    {
        var builder = CreateBuilder("Development");
        builder.Configuration["Azure:ApplicationCredential:Source"] = source;

        var credential = builder.AddApplicationAzureCredential();

        Assert.IsType<VisualStudioCredential>(credential);
        Assert.Same(credential, builder.Services.Single(service => service.ServiceType == typeof(TokenCredential)).ImplementationInstance);
    }

    [Fact]
    public void DevelopmentDefaultsToAzureCli()
    {
        var builder = CreateBuilder("Development");

        Assert.IsType<AzureCliCredential>(builder.AddApplicationAzureCredential());
    }

    [Fact]
    public void ProductionDefaultsToManagedIdentity()
    {
        var builder = CreateBuilder("Production");
        builder.Configuration["Azure:ApplicationCredential:ManagedIdentityClientId"] = "11111111-1111-1111-1111-111111111111";

        Assert.IsType<ManagedIdentityCredential>(builder.AddApplicationAzureCredential());
    }

    [Fact]
    public void UnknownSourceListsVisualStudioAsAnOption()
    {
        var builder = CreateBuilder("Development");
        builder.Configuration["Azure:ApplicationCredential:Source"] = "unknown";

        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddApplicationAzureCredential());

        Assert.Contains("VisualStudio", exception.Message);
    }

    private static HostApplicationBuilder CreateBuilder(string environment) =>
        Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, EnvironmentName = environment });
}
