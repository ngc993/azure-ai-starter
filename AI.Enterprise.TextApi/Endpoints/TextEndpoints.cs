using System.Text;
using System.Text.Json;
using AI.Enterprise.Agents;
using AI.Enterprise.Core;
using static AI.Enterprise.TextApi.RequestIdentity;

namespace AI.Enterprise.TextApi;

internal static class TextEndpoints
{
    public static void MapTextEndpoints(this WebApplication app)
    {
        var privateApi = app.MapGroup("").RequireAuthorization("ProfileUser");
        privateApi.MapPost("/api/text", async (HttpContext context, ChatRequest request, AgentRunner agent, FoundryConversations conversations, ChatSettingsService settings, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.ConversationId))
                return (IResult)Results.BadRequest("Message and conversation ID are required.");
            var maxMessageLength = (await settings.GetAsync(cancellationToken)).MaxMessageLength;
            if (request.Message.Length > maxMessageLength) return Results.BadRequest($"Message exceeds the {maxMessageLength} character limit.");
            if (!ConversationMode.IsValid(request.Mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (request.AttachmentIds is { Length: > 0 }) return Results.BadRequest("Attachments require the streaming endpoint.");
            if (!await conversations.ExistsAsync(request.ConversationId, request.Mode!, Owner(context), cancellationToken)) return Results.NotFound();
            try { return Results.Ok(await agent.RunAsync(request.ConversationId, request.Message, request.Mode!, UserGroups(context), cancellationToken, targetAgentId: request.AgentId)); }
            catch (AgentUnavailableException ex) { return Results.BadRequest(ex.Message); }
            catch (FoundryResponseException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway); }
        });
        privateApi.MapPost("/api/text/stream", async (HttpContext context, ChatRequest request, AgentRunner agent, FoundryConversations conversations, AttachmentStore attachments, ChatSettingsService settings, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.ConversationId))
                return (IResult)Results.BadRequest("Message and conversation ID are required.");
            var maxMessageLength = (await settings.GetAsync(cancellationToken)).MaxMessageLength;
            if (request.Message.Length > maxMessageLength) return Results.BadRequest($"Message exceeds the {maxMessageLength} character limit.");
            if (!ConversationMode.IsValid(request.Mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(request.ConversationId, request.Mode!, Owner(context), cancellationToken)) return Results.NotFound();

            var attachmentIds = new List<Guid>();
            var attachmentContent = new List<object>();
            if (request.AttachmentIds is { Length: > 0 })
            {
                if (request.AttachmentIds.Length > AttachmentPolicy.MaxAttachmentsPerMessage) return Results.BadRequest("A maximum of three attachments is allowed.");
                foreach (var rawId in request.AttachmentIds)
                {
                    if (!Guid.TryParse(rawId, out var attachmentId) || attachmentIds.Contains(attachmentId)) return Results.BadRequest("Invalid attachments.");
                    var file = await attachments.FindAsync(request.ConversationId, request.Mode!, attachmentId, cancellationToken);
                    if (file is null || file.MessageId is not null) return Results.BadRequest("An attachment is unavailable or has already been sent.");
                    var bytes = await attachments.ReadAsync(file, cancellationToken);
                    if (file.Info.ContentType == "text/plain") attachmentContent.Add(new { type = "input_text", text = $"Attachment {file.Info.Name}:\n{Encoding.UTF8.GetString(bytes)}" });
                    else if (file.Info.ContentType == "application/pdf") attachmentContent.Add(new { type = "input_file", filename = file.Info.Name, file_data = $"data:{file.Info.ContentType};base64,{Convert.ToBase64String(bytes)}" });
                    else attachmentContent.Add(new { type = "input_image", image_url = $"data:{file.Info.ContentType};base64,{Convert.ToBase64String(bytes)}", detail = "auto" });
                    attachmentIds.Add(attachmentId);
                }
            }

            context.Response.ContentType = "application/x-ndjson; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Accel-Buffering"] = "no";
            async Task WriteEventAsync(object value)
            {
                await context.Response.WriteAsync(JsonSerializer.Serialize(value, JsonSerializerOptions.Web) + "\n", cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }

            try
            {
                await WriteEventAsync(new { type = "status", message = "Preparing response..." });
                var result = await agent.RunAsync(request.ConversationId, request.Message, request.Mode!, UserGroups(context), cancellationToken,
                    delta => WriteEventAsync(new { type = "delta", text = delta }),
                    () => WriteEventAsync(new { type = "tool", message = "Using a tool..." }),
                    request.AgentId, attachmentContent.Count == 0 ? null : attachmentContent,
                    attachmentIds.Count == 0 ? null : async messageId =>
                    {
                        await attachments.BindToMessageAsync(request.ConversationId, request.Mode!, attachmentIds, messageId, cancellationToken);
                        await WriteEventAsync(new { type = "accepted", messageId });
                    });
                await WriteEventAsync(new { type = "done", result });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (FoundryRateLimitException ex)
            {
                await WriteEventAsync(new { type = "error", message = $"Azure Foundry is rate limited. Try again in {Math.Max(1, Math.Ceiling(ex.RetryAfter.TotalSeconds))} seconds." });
            }
            catch (AgentUnavailableException ex)
            {
                await WriteEventAsync(new { type = "error", message = ex.Message });
            }
            catch (FoundryResponseException ex)
            {
                await WriteEventAsync(new { type = "error", message = ex.Message });
            }
            catch (Exception ex)
            {
                app.Logger.LogError(ex, "Text response stream failed.");
                await WriteEventAsync(new { type = "error", message = "The response was interrupted. Check the conversation before retrying." });
            }
            return Results.Empty;
        });
    }
}
