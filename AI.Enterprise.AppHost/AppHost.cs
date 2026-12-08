using Aspire.Hosting.Foundry;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddAzureContainerAppEnvironment("azure");
var foundry = builder.AddFoundry("foundry");
var foundryProject = foundry.AddProject("ai-enterprise");
var model = foundryProject.AddModelDeployment("gpt-61-terra", FoundryModel.OpenAI.Gpt61Terra);

var mcpServer = builder.AddDotnetProject("ai-enterprise-mcpserver", "../AI.Enterprise.McpServer/AI.Enterprise.McpServer.csproj")
    .WithReference(foundryProject)
    .WithReference(model)
    .WithEnvironment("Foundry__CredentialSource", builder.Configuration["Foundry:CredentialSource"] ?? "Default")
    .WithEnvironment("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", builder.Configuration["Telemetry:CaptureMessageContent"] ?? "false");
var tenantId = builder.Configuration["Azure:TenantId"];
if (!string.IsNullOrWhiteSpace(tenantId))
{
    mcpServer.WithEnvironment("Foundry__TenantId", tenantId);
}
var textApi = builder.AddDotnetProject("ai-enterprise-textapi", "../AI.Enterprise.TextApi/AI.Enterprise.TextApi.csproj")
    .WithReference(foundryProject)
    .WithReference(model)
    .WithEnvironment("MCP_URL", mcpServer.GetEndpoint("http"));
var voiceApi = builder.AddDotnetProject("ai-enterprise-voiceapi", "../AI.Enterprise.VoiceApi/AI.Enterprise.VoiceApi.csproj")
    .WithReference(foundryProject)
    .WithReference(model)
    .WithEnvironment("MCP_URL", mcpServer.GetEndpoint("http"));

builder.AddViteApp("ai-enterprise-web", "../AI.Enterprise.Web")
    .WithEnvironment("TEXT_API_URL", textApi.GetEndpoint("http"))
    .WithEnvironment("VOICE_API_URL", voiceApi.GetEndpoint("http"))
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.Build().Run();
