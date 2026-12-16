using AI.Enterprise.Database.Bootstrap;
using Azure;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();
var credential = builder.AddApplicationAzureCredential();
builder.AddNpgsqlDataSource("agentdb");
using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Secrets.Initializer");
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
try
{
    var endpoint = builder.Configuration.GetConnectionString("application-secrets");
    if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("Configure the HTTPS application-secrets Key Vault reference.");
    var client = new SecretClient(uri, credential);
    await InitializationLock.RunSecretInitializationAsync(host.Services.GetRequiredService<NpgsqlDataSource>(), async () =>
    {
        const string name = "admin-group-id";
        // Metadata discovery also preserves disabled or expired secrets.
        var exists = false;
        try
        {
            await foreach (var _ in client.GetPropertiesOfSecretVersionsAsync(name, timeout.Token))
            {
                exists = true;
                break;
            }
        }
        catch (RequestFailedException exception) when (exception.Status == 404) { }
        if (exists)
        {
            logger.LogInformation("Existing admin-group-id secret preserved without creating a version.");
            return;
        }

        var initialValue = builder.Configuration["SecretInitialization:AdminGroupId"];
        if (!Guid.TryParse(initialValue, out var groupId) || groupId == Guid.Empty)
            throw new InvalidOperationException("The admin-group-id secret is absent. Supply a non-empty group object ID through the Aspire admin-group-id secret parameter.");
        await client.SetSecretAsync(new KeyVaultSecret(name, groupId.ToString())
        {
            Properties = { ContentType = "text/plain" }
        }, timeout.Token);
        logger.LogInformation("Missing admin-group-id secret created.");
    }, timeout.Token);
    return 0;
}
catch (RequestFailedException exception)
{
    logger.LogError("Key Vault initialization failed (HTTP {Status}, code {Code}). The initializer requires Key Vault Secrets Officer and network access. No secret value is logged.", exception.Status, exception.ErrorCode);
    return 1;
}
catch (OperationCanceledException)
{
    logger.LogError("Key Vault initialization timed out. Check PostgreSQL and Key Vault availability.");
    return 1;
}
catch (Exception exception)
{
    logger.LogError(exception, "Key Vault initialization failed. Dependent services must not start.");
    return 1;
}
