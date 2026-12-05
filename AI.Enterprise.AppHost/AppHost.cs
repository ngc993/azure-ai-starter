var builder = DistributedApplication.CreateBuilder(args);

var textApi = builder.AddDotnetProject("ai-enterprise-textapi", "../AI.Enterprise.TextApi/AI.Enterprise.TextApi.csproj");
var voiceApi = builder.AddDotnetProject("ai-enterprise-voiceapi", "../AI.Enterprise.VoiceApi/AI.Enterprise.VoiceApi.csproj");

builder.AddViteApp("ai-enterprise-web", "../AI.Enterprise.Web")
    .WithEnvironment("TEXT_API_URL", textApi.GetEndpoint("http"))
    .WithEnvironment("VOICE_API_URL", voiceApi.GetEndpoint("http"));

builder.Build().Run();
