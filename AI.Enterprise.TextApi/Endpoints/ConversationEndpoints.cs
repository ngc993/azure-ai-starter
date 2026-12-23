using AI.Enterprise.Agents;
using AI.Enterprise.Core;
using static AI.Enterprise.TextApi.RequestIdentity;

namespace AI.Enterprise.TextApi;

internal static class ConversationEndpoints
{
    public static void MapConversationEndpoints(this WebApplication app)
    {
        var privateApi = app.MapGroup("").RequireAuthorization("ProfileUser");
        privateApi.MapGet("/api/conversations", async (HttpContext context, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
            ConversationMode.IsValid(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, Owner(context), cancellationToken)) : Results.BadRequest("Mode must be work or personal."));
        privateApi.MapGet("/api/conversations/voice", async (HttpContext context, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
            ConversationMode.IsValid(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, Owner(context), cancellationToken, voice: true)) : Results.BadRequest("Mode must be work or personal."));
        privateApi.MapPost("/api/conversations/voice", async (HttpContext context, CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Title) || !ConversationMode.IsValid(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
            return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, Owner(context), cancellationToken, voice: true));
        });
        privateApi.MapGet("/api/conversations/voice/{id}/messages", async (HttpContext context, string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return (IResult)Results.NotFound();
            return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
        });
        privateApi.MapPost("/api/conversations/voice/{id}/messages", async (HttpContext context, string id, string? mode, VoiceTranscriptMessage[] messages, FoundryConversations conversations, CancellationToken cancellationToken) =>
        {
            if (messages.Length is < 1 or > 20 || messages.Any(message => message is null || message.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 20_000))
                return (IResult)Results.BadRequest("One to twenty text messages are required.");
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return Results.NotFound();
            await conversations.AppendVoiceMessagesAsync(id, messages, cancellationToken);
            return Results.NoContent();
        });
        privateApi.MapDelete("/api/conversations/voice/{id}", async (HttpContext context, string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.DeleteAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return (IResult)Results.NotFound();
            return Results.NoContent();
        });
        privateApi.MapPost("/api/conversations", async (HttpContext context, CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Title) || !ConversationMode.IsValid(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
            return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, Owner(context), cancellationToken));
        });
        privateApi.MapGet("/api/conversations/{id}/messages", async (HttpContext context, string id, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return (IResult)Results.NotFound();
            var messages = await conversations.MessagesAsync(id, cancellationToken);
            var files = await attachments.ForConversationAsync(id, mode!, cancellationToken);
            return Results.Ok(messages.Select(message => new { message.Id, message.Role, message.Text, message.Metadata, Attachments = files.GetValueOrDefault(message.Id) ?? [] }));
        });
        privateApi.MapDelete("/api/conversations/{id}", async (HttpContext context, string id, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
            await attachments.DeleteConversationAsync(id, mode!, cancellationToken);
            if (!await conversations.DeleteAsync(id, mode!, Owner(context), cancellationToken)) return (IResult)Results.NotFound();
            return Results.NoContent();
        });
    }
}
