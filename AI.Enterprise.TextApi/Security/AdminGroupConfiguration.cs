using Azure;
using Azure.Core;
using Azure.Security.KeyVault.Secrets;

namespace AI.Enterprise.TextApi;

internal static class AdminGroupConfiguration
{
    private const string SecretName = "admin-group-id";

    public static async Task<Guid?> LoadAsync(IConfiguration configuration, TokenCredential credential, ILogger logger, CancellationToken cancellationToken = default)
    {
        var endpoint = configuration.GetConnectionString("application-secrets");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var vaultUri) || vaultUri.Scheme != Uri.UriSchemeHttps)
        {
            logger.LogWarning("Agent administration is disabled because the Key Vault endpoint is not configured.");
            return null;
        }

        try
        {
            var secret = await new SecretClient(vaultUri, credential).GetSecretAsync(SecretName, cancellationToken: cancellationToken);
            if (Guid.TryParse(secret.Value.Value, out var groupId) && groupId != Guid.Empty) return groupId;
            logger.LogWarning("Agent administration is disabled because the Key Vault administrator group secret is invalid.");
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            logger.LogWarning("Agent administration is disabled because the Key Vault administrator group secret is missing.");
        }
        return null;
    }
}
