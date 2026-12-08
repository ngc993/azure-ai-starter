using AI.Enterprise.Agents;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("agentdb");
builder.AddRedisClient("agentcache");
builder.Services.AddAgentServices();

var app = builder.Build();
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (FoundryRateLimitException ex) when (!context.Response.HasStarted)
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(ex.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await context.Response.WriteAsJsonAsync(new { message = "Azure Foundry is temporarily rate limited. Wait and try again. If the problem persists, check the deployment quota." }, context.RequestAborted);
    }
});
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
app.MapGet("/api/conversations", async (string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
    IsMode(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, cancellationToken)) : Results.BadRequest("Mode must be work or personal."));
app.MapGet("/api/conversations/voice", async (string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
    IsMode(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, cancellationToken, voice: true)) : Results.BadRequest("Mode must be work or personal."));
app.MapPost("/api/conversations/voice", async (CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || !IsMode(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, cancellationToken, voice: true));
});
app.MapGet("/api/conversations/voice/{id}/messages", async (string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
});
app.MapPost("/api/conversations/voice/{id}/messages", async (string id, string? mode, VoiceTranscriptMessage[] messages, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (messages.Length is < 1 or > 20 || messages.Any(message => message is null || message.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 20_000))
        return (IResult)Results.BadRequest("One to twenty text messages are required.");
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, cancellationToken, voice: true)) return Results.NotFound();
    await conversations.AppendVoiceMessagesAsync(id, messages, cancellationToken);
    return Results.NoContent();
});
app.MapDelete("/api/conversations/voice/{id}", async (string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.DeleteAsync(id, mode!, cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
app.MapPost("/api/conversations", async (CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || !IsMode(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, cancellationToken));
});
app.MapGet("/api/conversations/{id}/messages", async (string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, cancellationToken)) return (IResult)Results.NotFound();
    return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
});
app.MapDelete("/api/conversations/{id}", async (string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.DeleteAsync(id, mode!, cancellationToken)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
app.MapPost("/api/text", async (ChatRequest request, AgentRunner agent, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.ConversationId))
        return (IResult)Results.BadRequest("Message and conversation ID are required.");
    if (!IsMode(request.Mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(request.ConversationId, request.Mode!, cancellationToken)) return Results.NotFound();
    return Results.Ok(await agent.RunAsync(request.ConversationId, request.Message, request.Mode!, cancellationToken));
});
app.Run();

static bool IsMode(string? mode) => mode is "work" or "personal";
