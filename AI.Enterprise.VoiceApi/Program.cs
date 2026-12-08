using AI.Enterprise.VoiceApi;
using Azure.Core;
using Azure.Identity;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(VoiceTelemetry.Name))
    .WithMetrics(metrics => metrics.AddMeter(VoiceTelemetry.Name));
builder.Services.AddSingleton<TokenCredential>(_ => builder.Configuration["Foundry:CredentialSource"] switch
{
    "InteractiveBrowser" => new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
    {
        TenantId = builder.Configuration["Foundry:TenantId"]
    }),
    null or "Default" => new DefaultAzureCredential(),
    var source => throw new InvalidOperationException($"Unsupported Foundry credential source: {source}.")
});

var app = builder.Build();
app.UseWebSockets();
app.MapDefaultEndpoints();
app.MapGet("/api/voice/realtime", RealtimeWebSocket.HandleAsync);
app.MapGet("/api/voice/transcription", TranscriptionWebSocket.HandleAsync);
app.Run();

