using Aspire.Hosting.Foundry;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);
var agentSettings = builder.Configuration.GetSection("Agents:EnterpriseAssistant");
var deploymentName = agentSettings["DeploymentName"] ?? "gpt-61-terra";

builder.AddAzureContainerAppEnvironment("azure");
var foundry = builder.AddFoundry("foundry");
var foundryProject = foundry.AddProject("ai-enterprise");
var model = foundryProject.AddModelDeployment(deploymentName, FoundryModel.OpenAI.Gpt61Terra);
var realtimeModel = foundryProject.AddModelDeployment("voice-realtime", "gpt-realtime-2.1-mini", "2026-07-07", "OpenAI")
    .WithProperties(deployment => deployment.SkuName = "GlobalStandard");
var transcriptionModel = foundryProject.AddModelDeployment("mai-transcribe-2-streaming", "MAI-Transcribe-2-Streaming", "2026-08-06", "Microsoft")
    .WithProperties(deployment => deployment.SkuName = "GlobalStandard");
var database = builder.AddPostgres("postgres")
    .WithDataVolume()
    .AddDatabase("agentdb");
var cache = builder.AddRedis("agentcache");
var tenantId = builder.Configuration["Azure:TenantId"];

var mcpServer = builder.AddDotnetProject("ai-enterprise-mcpserver", "../AI.Enterprise.McpServer/AI.Enterprise.McpServer.csproj")
    .WithReference(foundryProject)
    .WithReference(model)
    .WithEnvironment("Foundry__CredentialSource", builder.Configuration["Foundry:CredentialSource"] ?? "Default");
var personalMcpServer = builder.AddDotnetProject("ai-enterprise-personal-mcpserver", "../AI.Enterprise.PersonalMcpServer/AI.Enterprise.PersonalMcpServer.csproj");
var textApi = AddAgentApi("ai-enterprise-textapi", "../AI.Enterprise.TextApi/AI.Enterprise.TextApi.csproj");
var voiceApi = builder.AddDotnetProject("ai-enterprise-voiceapi", "../AI.Enterprise.VoiceApi/AI.Enterprise.VoiceApi.csproj")
    .WithReference(realtimeModel)
    .WaitFor(realtimeModel)
    .WithReference(transcriptionModel)
    .WaitFor(transcriptionModel)
    .WithEnvironment("Foundry__CredentialSource", builder.Configuration["Foundry:CredentialSource"] ?? "Default")
    .WithEnvironment("WORK_MCP_URL", mcpServer.GetEndpoint("http"))
    .WithEnvironment("PERSONAL_MCP_URL", personalMcpServer.GetEndpoint("http"))
    .WithEnvironment("PERSONAL_SEARCH_URL", builder.Configuration["PERSONAL_SEARCH_URL"] ?? "");

if (!string.IsNullOrWhiteSpace(tenantId))
{
    mcpServer.WithEnvironment("Foundry__TenantId", tenantId);
    voiceApi.WithEnvironment("Foundry__TenantId", tenantId);
}

builder.AddViteApp("ai-enterprise-web", "../AI.Enterprise.Web")
    .WithEnvironment("TEXT_API_URL", textApi.GetEndpoint("http"))
    .WithEnvironment("VOICE_API_URL", voiceApi.GetEndpoint("http"))
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.Build().Run();

IResourceBuilder<DotnetProjectResource> AddAgentApi(string name, string projectPath)
{
    var api = builder.AddDotnetProject(name, projectPath)
        .WithReference(database)
        .WaitFor(database)
        .WithReference(cache)
        .WaitFor(cache)
        .WithReference(foundryProject)
        .WithReference(model)
        .WithEnvironment("Foundry__CredentialSource", builder.Configuration["Foundry:CredentialSource"] ?? "Default")
        .WithEnvironment("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", builder.Configuration["OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT"] ?? "false")
        .WithEnvironment("WORK_MCP_URL", mcpServer.GetEndpoint("http"))
        .WithEnvironment("PERSONAL_MCP_URL", personalMcpServer.GetEndpoint("http"))
        .WithEnvironment("PERSONAL_SEARCH_URL", builder.Configuration["PERSONAL_SEARCH_URL"] ?? "");

    var compactionThreshold = builder.Configuration["Foundry:CompactionThreshold"];
    if (!string.IsNullOrWhiteSpace(compactionThreshold))
    {
        api.WithEnvironment("Foundry__CompactionThreshold", compactionThreshold);
    }

    foreach (var agentSection in builder.Configuration.GetSection("Agents").GetChildren())
    {
        foreach (var setting in agentSection.GetChildren())
        {
            if (setting.Value is { } value)
            {
                api.WithEnvironment($"Agents__{agentSection.Key}__{setting.Key}", value);
            }
        }
    }

    if (!string.IsNullOrWhiteSpace(tenantId))
    {
        api.WithEnvironment("Foundry__TenantId", tenantId);
    }

    return api;
}

