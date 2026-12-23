using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Extensions.Hosting;

public static class AzureCredentials
{
    public static TokenCredential AddApplicationAzureCredential(this IHostApplicationBuilder builder)
    {
        var source = builder.Configuration["Azure:ApplicationCredential:Source"]?.Trim();
        if (string.IsNullOrEmpty(source)) source = builder.Environment.IsDevelopment() ? "AzureCli" : "ManagedIdentity";

        TokenCredential credential;
        if (source.Equals("AzureCli", StringComparison.OrdinalIgnoreCase))
        {
            var tenant = builder.Configuration["Azure:ApplicationCredential:TenantId"] ?? builder.Configuration["Foundry:TenantId"];
            credential = new AzureCliCredential(new AzureCliCredentialOptions { TenantId = tenant });
        }
        else if (source.Equals("VisualStudio", StringComparison.OrdinalIgnoreCase))
        {
            var tenant = builder.Configuration["Azure:ApplicationCredential:TenantId"] ?? builder.Configuration["Foundry:TenantId"];
            credential = new VisualStudioCredential(new VisualStudioCredentialOptions { TenantId = tenant });
        }
        else if (source.Equals("ManagedIdentity", StringComparison.OrdinalIgnoreCase))
        {
            var clientId = builder.Configuration["Azure:ApplicationCredential:ManagedIdentityClientId"] ?? builder.Configuration["AZURE_CLIENT_ID"];
            if (!Guid.TryParse(clientId, out var identityId) || identityId == Guid.Empty)
                throw new InvalidOperationException("Configure Azure:ApplicationCredential:ManagedIdentityClientId (or AZURE_CLIENT_ID) with the client ID of an assigned managed identity.");
            credential = new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(identityId.ToString()));
        }
        else
        {
            throw new InvalidOperationException("Azure:ApplicationCredential:Source must be AzureCli, VisualStudio, or ManagedIdentity.");
        }

        builder.Services.AddSingleton(credential);
        return credential;
    }
}
