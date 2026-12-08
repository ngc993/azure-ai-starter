var builder = DistributedApplication.CreateBuilder(args);

builder.AddAzureContainerAppEnvironment("azure");

var mcpServer = builder.AddDotnetProject("ai-enterprise-mcpserver", "../AI.Enterprise.McpServer/AI.Enterprise.McpServer.csproj");
var textApi = builder.AddDotnetProject("ai-enterprise-textapi", "../AI.Enterprise.TextApi/AI.Enterprise.TextApi.csproj")
    .WithEnvironment("MCP_URL", mcpServer.GetEndpoint("http"));
var voiceApi = builder.AddDotnetProject("ai-enterprise-voiceapi", "../AI.Enterprise.VoiceApi/AI.Enterprise.VoiceApi.csproj")
    .WithEnvironment("MCP_URL", mcpServer.GetEndpoint("http"));

builder.AddViteApp("ai-enterprise-web", "../AI.Enterprise.Web")
    .WithEnvironment("TEXT_API_URL", textApi.GetEndpoint("http"))
    .WithEnvironment("VOICE_API_URL", voiceApi.GetEndpoint("http"))
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();

builder.Build().Run();
