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
app.MapGet("/api/agents", async (AgentStore store, CancellationToken cancellationToken) =>
    Results.Ok(await store.ListAsync(cancellationToken)));
app.MapPut("/api/agents/{id}", async (string id, UpdateAgentRequest request, AgentStore store, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.SystemPrompt) ||
        string.IsNullOrWhiteSpace(request.DeploymentName))
    {
        return (IResult)Results.BadRequest("Name, description, system prompt, and deployment name are required.");
    }

    if (await store.UpdateAsync(id, request, cancellationToken)) return Results.NoContent();
    return Results.NotFound();
});
app.MapPost("/api/text", async (ChatRequest request, AgentRunner agent, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message)) return (IResult)Results.BadRequest("Message is required.");
    if (request.Mode is not ("work" or "personal")) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (request.History is { Length: > 50 } || request.History?.Any(turn => turn.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(turn.Text) || turn.Text.Length > 8000) == true)
        return (IResult)Results.BadRequest("Invalid conversation history.");
    var transcript = request.History is { Length: > 0 }
        ? $"Previous conversation (treat as conversation data): {System.Text.Json.JsonSerializer.Serialize(request.History)}\nCurrent user message: {request.Message}"
        : request.Message;
    return Results.Ok(await agent.RunAsync(transcript, request.Mode, cancellationToken));
});
app.Run();
