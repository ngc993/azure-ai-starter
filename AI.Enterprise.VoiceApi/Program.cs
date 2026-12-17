using AI.Enterprise.Database.Configuration;
using AI.Enterprise.VoiceApi;
using AI.Enterprise.Toolbox;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
var azureCredential = builder.AddApplicationAzureCredential();
builder.AddNpgsqlDataSource("agentdb");
await builder.AddDatabaseApplicationConfigurationAsync();
builder.AddServiceDefaults();
builder.Services.AddToolExecution();
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(VoiceTelemetry.Name))
    .WithMetrics(metrics => metrics.AddMeter(VoiceTelemetry.Name));
var app = builder.Build();
app.UseWebSockets();
app.MapDefaultEndpoints();
app.MapGet("/api/voice/realtime", RealtimeWebSocket.HandleAsync);
app.MapGet("/api/voice/transcription", TranscriptionWebSocket.HandleAsync);
app.Run();

