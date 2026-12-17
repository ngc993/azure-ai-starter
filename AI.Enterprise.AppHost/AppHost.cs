using Aspire.Hosting.Foundry;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Azure.EntraId.Provisioning;
using Aspire.Hosting.Azure;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Storage;

using Azure.Provisioning.KeyVault;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

using AI.Enterprise.AppHost.Resources;

var builder = DistributedApplication.CreateBuilder(args);


var agentSettings = builder.Configuration.GetSection("Agents:EnterpriseAssistant");
var deploymentName = agentSettings["DeploymentName"] ?? "gpt-61-terra";

ContainerEnvironmentResource.Add(builder);


var keyVault = KeyVaultResource.Add(builder);
var foundry = FoundryResources.Add(builder);
var foundryProject = FoundryResources.AddProject(foundry);
var model = FoundryResources.AddChatModel(foundryProject, deploymentName, ResourceSkus.Read(builder, "ChatModel", "GlobalStandard"));
var realtimeModel = FoundryResources.AddRealtimeModel(foundryProject, ResourceSkus.Read(builder, "RealtimeModel", "GlobalStandard"));
var transcriptionModel = FoundryResources.AddTranscriptionModel(foundryProject, ResourceSkus.Read(builder, "TranscriptionModel", "GlobalStandard"));
var database = DatabaseResource.Add(builder);
var databaseMigrator = DatabaseMigratorResource.Add(builder, database);
var secretsInitializer = SecretsInitializerResource.Add(builder, keyVault, database, databaseMigrator);
var cache = CacheResource.Add(builder);
var attachmentStorage = StorageResource.Add(builder);
var attachmentBlobs = StorageResource.AddBlobs(attachmentStorage);
var tenantId = builder.Configuration["Azure:TenantId"];

var mcpServer = WorkMcpResource.Add(builder);
var personalMcpServer = PersonalMcpResource.Add(builder);
var textApi = TextApiResource.Add(builder, database, cache, attachmentBlobs, foundryProject, model, mcpServer, personalMcpServer, deploymentName, tenantId);

var apiIdentity = IdentityResources.AddApi(builder);
var spaIdentity = IdentityResources.AddWeb(builder, apiIdentity);
textApi.WithReference(apiIdentity).WithReference(spaIdentity, connectionName: "Identity:Web");
var voiceApi = VoiceApiResource.Add(builder, foundryProject, realtimeModel, transcriptionModel, mcpServer, personalMcpServer);
var developmentTunnels = builder.Configuration.GetValue<bool>("Toolbox:UseDevelopmentMcp");
if (developmentTunnels && !(builder.ExecutionContext.IsRunMode && builder.Environment.IsDevelopment()))
    throw new InvalidOperationException("Development MCP toolboxes are supported only in local Development runs.");
var personalToolbox = PersonalToolboxResource.Add(foundryProject, developmentTunnels);
if (developmentTunnels)
{
    // The installed Foundry/Aspire endpoint overload uses the tunnel root, so enable its compatibility route explicitly.
    mcpServer.WithEnvironment("Mcp__EnableLegacyRootEndpoint", "true");
    personalMcpServer.WithEnvironment("Mcp__EnableLegacyRootEndpoint", "true");
    var tunnel = builder.AddDevTunnel("mcp-development")
        .WithReference(mcpServer.GetEndpoint("http"), allowAnonymous: true)
        .WithReference(personalMcpServer.GetEndpoint("http"), allowAnonymous: true)
        .WaitFor(mcpServer)
        .WaitFor(personalMcpServer);
    var workEndpoint = tunnel.GetEndpoint(mcpServer, "http");
    var personalEndpoint = tunnel.GetEndpoint(personalMcpServer, "http");
    var workToolbox = McpToolboxResource.AddWork(foundryProject, workEndpoint);
    McpToolboxResource.AddPersonal(personalToolbox, personalEndpoint);
    if (builder.Configuration.GetValue<bool>("Toolbox:ReuseExistingDevelopmentToolboxes"))
    {
        // Aspire's readiness probe expects a different MCP name separator than Foundry returns.
        workToolbox.RunAsExisting();
        personalToolbox.RunAsExisting();
    }
    foreach (var api in new[] { textApi, voiceApi })
        api.WithReference(workToolbox).WaitFor(workToolbox)
            .WithEnvironment("Toolbox__UseDevelopmentMcp", "true")
            .WithEnvironment("Toolbox__WorkMcpEndpoint", workEndpoint)
            .WithEnvironment("Toolbox__PersonalMcpEndpoint", personalEndpoint);
}
textApi.WithReference(personalToolbox).WaitFor(personalToolbox);
voiceApi.WithReference(personalToolbox).WaitFor(personalToolbox);
foreach (var api in new[] { textApi, voiceApi })
{
    api.WithEnvironment("Toolbox__UseDevelopmentMcp", developmentTunnels ? "true" : "false");
    foreach (var setting in builder.Configuration.GetSection("Tools").AsEnumerable())
        if (setting.Value is { } value) api.WithEnvironment(setting.Key.Replace(":", "__"), value);
}
foreach (var setting in builder.Configuration.GetSection("Voice:Tools").AsEnumerable())
    if (setting.Value is { } value) voiceApi.WithEnvironment(setting.Key.Replace(":", "__"), value);

ConfigureApplicationCredential(textApi);
ConfigureApplicationCredential(voiceApi);
ConfigureApplicationCredential(secretsInitializer);
textApi.WaitForCompletion(secretsInitializer);


foreach (var service in new[] { textApi, voiceApi })
    service.WithReference(database).WaitForCompletion(databaseMigrator).WithReference(keyVault).WaitFor(keyVault);

if (builder.ExecutionContext.IsPublishMode && builder.Configuration.GetValue<bool>("Azure:ProvisionApplicationIdentity"))
{
    var applicationIdentity = RuntimeIdentityResource.Add(builder);
    var initializationIdentity = builder.AddAzureUserAssignedIdentity("ai-enterprise-secrets-initializer-identity")
        .WithRoleAssignments(keyVault, KeyVaultBuiltInRole.KeyVaultSecretsOfficer);
    secretsInitializer.WithAzureUserAssignedIdentity(initializationIdentity)
        .WithRoleAssignments(keyVault, Array.Empty<KeyVaultBuiltInRole>())
        .WithEnvironment("Azure__ApplicationCredential__ManagedIdentityClientId", initializationIdentity.Resource.ClientId);
    applicationIdentity.WithRoleAssignments(keyVault, KeyVaultBuiltInRole.KeyVaultSecretsUser);
    // Foundry User is not yet exposed by the provisioning SDK's built-in role list.
    applicationIdentity.WithAnnotation(new RoleAssignmentAnnotation(foundry.Resource,
        new HashSet<RoleDefinition> { new("53ca6127-db72-4b80-b1b0-d745d6d5456d", "FoundryUser") }));

    textApi.WithAzureUserAssignedIdentity(applicationIdentity)
        .WithRoleAssignments(foundry, CognitiveServicesBuiltInRole.CognitiveServicesOpenAIUser)
        .WithRoleAssignments(attachmentStorage, StorageBuiltInRole.StorageBlobDataContributor)
        .WithEnvironment("Azure__ApplicationCredential__ManagedIdentityClientId", applicationIdentity.Resource.ClientId);
    voiceApi.WithAzureUserAssignedIdentity(applicationIdentity)
        .WithRoleAssignments(foundry, Array.Empty<CognitiveServicesBuiltInRole>())
        .WithEnvironment("Azure__ApplicationCredential__ManagedIdentityClientId", applicationIdentity.Resource.ClientId);
    foreach (var service in new[] { textApi, voiceApi })
        service.WithRoleAssignments(keyVault, Array.Empty<KeyVaultBuiltInRole>());
}

if (!string.IsNullOrWhiteSpace(tenantId))
{
    voiceApi.WithEnvironment("Foundry__TenantId", tenantId);
}

var web = WebResource.Add(builder, textApi, voiceApi);

// Aspire resolves the browser origin after allocating the endpoint and publishes it as HTTPS.
// Move the generated URI expression to the SPA platform for MSAL's authorization code flow.
IdentityResources.ConfigureRedirects(spaIdentity, web);

builder.Build().Run();

void ConfigureApplicationCredential(IResourceBuilder<DotnetProjectResource> api)
{
    foreach (var setting in new[] { "Source", "TenantId", "ManagedIdentityClientId" })
    {
        var value = builder.Configuration[$"Azure:ApplicationCredential:{setting}"];
        if (!string.IsNullOrWhiteSpace(value)) api.WithEnvironment($"Azure__ApplicationCredential__{setting}", value);
    }
    var configurationLabel = builder.Configuration["ApplicationConfiguration:Environment"];
    if (!string.IsNullOrWhiteSpace(configurationLabel)) api.WithEnvironment("ApplicationConfiguration__Environment", configurationLabel);
}


