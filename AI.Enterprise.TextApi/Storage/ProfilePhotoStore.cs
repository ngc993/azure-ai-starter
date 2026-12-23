using System.Security.Claims;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace AI.Enterprise.TextApi;

public sealed class ProfilePhotoStore(BlobServiceClient blobs)
{
    public const int MaxBytes = 2 * 1024 * 1024;
    private readonly BlobContainerClient container = blobs.GetBlobContainerClient("profile-photos");

    private BlobClient Photo(ClaimsPrincipal user) => container.GetBlobClient(
        $"{Guid.Parse(user.FindFirst("tid")!.Value):N}/{Guid.Parse(user.FindFirst("oid")!.Value):N}");

    private static string ContentType(byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new ArgumentException("The image must be between 1 byte and 2 MB.");
        if (bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 })) return "image/jpeg";
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        throw new ArgumentException("Choose a PNG, JPEG, or WebP image.");
    }

    public async Task SaveAsync(ClaimsPrincipal user, byte[] bytes, CancellationToken cancellationToken)
    {
        var type = ContentType(bytes);
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        await Photo(user).UploadAsync(BinaryData.FromBytes(bytes), new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = type }
        }, cancellationToken);
    }

    public async Task<(byte[] Bytes, string ContentType)?> ReadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        try
        {
            var response = await Photo(user).DownloadContentAsync(cancellationToken);
            var bytes = response.Value.Content.ToArray();
            return (bytes, ContentType(bytes));
        }
        catch (RequestFailedException ex) when (ex.Status == 404) { return null; }
    }

    public async Task DeleteAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        try { await Photo(user).DeleteIfExistsAsync(cancellationToken: cancellationToken); }
        catch (RequestFailedException ex) when (ex.Status == 404) { }
    }
}
