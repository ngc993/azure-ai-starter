using AI.Enterprise.Agents;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("agentdb");
builder.AddRedisClient("agentcache");
builder.Services.AddAgentServices();

var app = builder.Build();
await app.Services.GetRequiredService<AgentStore>().InitializeAsync();
app.MapDefaultEndpoints();
app.MapPost("/api/voice", async (ChatRequest request, AgentRunner agent, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message)) return (IResult)Results.BadRequest("Message is required.");
    return Results.Ok(await agent.RunAsync(request.Message, cancellationToken));
});
app.Run();
