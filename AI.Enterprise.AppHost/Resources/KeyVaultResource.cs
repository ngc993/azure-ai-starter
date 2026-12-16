using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning.KeyVault;

namespace AI.Enterprise.AppHost.Resources;

internal static class KeyVaultResource
{
    public static IResourceBuilder<AzureKeyVaultResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddAzureKeyVault("application-secrets").ConfigureInfrastructure(infrastructure =>
        {
            var sku = ResourceSkus.Read(builder, "KeyVault", "standard").ToLowerInvariant() switch
            {
                "standard" => KeyVaultSkuName.Standard,
                "premium" => KeyVaultSkuName.Premium,
                _ => throw new InvalidOperationException("Azure:Resources:KeyVault:Sku must be standard or premium.")
            };
            var vault = infrastructure.GetProvisionableResources().OfType<KeyVaultService>().Single();
            vault.Properties.Sku = new KeyVaultSku { Family = KeyVaultSkuFamily.A, Name = sku };
        });
}
