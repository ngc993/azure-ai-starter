using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning.Storage;

namespace AI.Enterprise.AppHost.Resources;

internal static class StorageResource
{
    public static IResourceBuilder<AzureStorageResource> Add(IDistributedApplicationBuilder builder) =>
        builder.AddAzureStorage("attachmentstorage")
            .ConfigureInfrastructure(infrastructure =>
            {
                var sku = ResourceSkus.Read(builder, "Storage", "Standard_LRS").ToUpperInvariant() switch
                {
                    "STANDARD_LRS" => StorageSkuName.StandardLrs,
                    "STANDARD_ZRS" => StorageSkuName.StandardZrs,
                    "STANDARD_GRS" => StorageSkuName.StandardGrs,
                    "STANDARD_RAGRS" => StorageSkuName.StandardRagrs,
                    "STANDARD_GZRS" => StorageSkuName.StandardGzrs,
                    "STANDARD_RAGZRS" => StorageSkuName.StandardRagzrs,
                    _ => throw new InvalidOperationException("Azure:Resources:Storage:Sku is not a supported standard storage SKU.")
                };
                var account = infrastructure.GetProvisionableResources().OfType<StorageAccount>().Single();
                account.Sku = new StorageSku { Name = sku };
            })
            .RunAsEmulator(azurite => azurite.WithDataVolume());

    public static IResourceBuilder<AzureBlobStorageResource> AddBlobs(IResourceBuilder<AzureStorageResource> storage) =>
        storage.AddBlobs("attachments");
}
