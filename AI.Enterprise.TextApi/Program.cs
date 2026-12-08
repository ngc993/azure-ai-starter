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
app.MapGet("/api/conversations", async (FoundryConversations conversations, CancellationToken cancellationToken) =>
    Results.Ok(await conversations.ListAsync(cancellationToken)));
app.MapGet("/api/conversations/voice", async (FoundryConversations conversations, CancellationToken cancellationToken) =>
    Results.Ok(await conversations.ListAsync(cancellationToken, voice: true)));
app.MapPost("/api/conversations/voice", async (CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title)) return (IResult)Results.BadRequest("Title is required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, cancellationToken, voice: true));
});
app.MapGet("/api/conversations/voice/{id}/messages", async (string id, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!await conversations.ExistsAsync(id, cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
});
app.MapPost("/api/conversations/voice/{id}/messages", async (string id, VoiceTranscriptMessage[] messages, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (messages.Length is < 1 or > 20 || messages.Any(message => message is null || message.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 20_000))
        return (IResult)Results.BadRequest("One to twenty text messages are required.");
    if (!await conversations.ExistsAsync(id, cancellationToken, voice: true)) return Results.NotFound();
    await conversations.AppendVoiceMessagesAsync(id, messages, cancellationToken);
    return Results.NoContent();
});
app.MapDelete("/api/conversations/voice/{id}", async (string id, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!await conversations.DeleteAsync(id, cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
app.MapPost("/api/conversations", async (CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title)) return (IResult)Results.BadRequest("Title is required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, cancellationToken));
});
app.MapGet("/api/conversations/{id}/messages", async (string id, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!await conversations.ExistsAsync(id, cancellationToken)) return (IResult)Results.NotFound();
    return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
});
app.MapDelete("/api/conversations/{id}", async (string id, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!await conversations.DeleteAsync(id, cancellationToken)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
app.MapPost("/api/text", async (ChatRequest request, AgentRunner agent, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.ConversationId))
        return (IResult)Results.BadRequest("Message and conversation ID are required.");
    if (!await conversations.ExistsAsync(request.ConversationId, cancellationToken)) return Results.NotFound();
    return Results.Ok(await agent.RunAsync(request.ConversationId, request.Message, cancellationToken));
});
app.Run();
