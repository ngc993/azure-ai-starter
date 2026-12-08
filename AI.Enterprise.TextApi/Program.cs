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
    return Results.Ok(await agent.RunAsync(request.Message, cancellationToken));
});
app.Run();
