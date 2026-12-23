using AI.Enterprise.Agents;
using AI.Enterprise.Core;
using static AI.Enterprise.TextApi.RequestIdentity;

namespace AI.Enterprise.TextApi;

internal static class AttachmentEndpoints
{
    public static void MapAttachmentEndpoints(this WebApplication app)
    {
        var privateApi = app.MapGroup("").RequireAuthorization("ProfileUser");
        privateApi.MapPost("/api/conversations/{id}/attachments", async (HttpContext context, string id, string? mode, HttpRequest request, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode) || !request.HasFormContentType) return (IResult)Results.BadRequest("A valid mode and multipart file are required.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
            if (request.ContentLength is > AttachmentPolicy.MaxFileBytes + 1024 * 1024) return Results.BadRequest("The upload is too large.");
            var form = await request.ReadFormAsync(cancellationToken);
            if (form.Files.Count != 1) return Results.BadRequest("Upload one file at a time.");
            var file = form.Files[0];
            var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(name) || name.Length > 160 || file.Length <= 0 || file.Length > AttachmentPolicy.MaxFileBytes)
                return Results.BadRequest("A filename and a file no larger than 5 MB are required.");
            try
            {
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, cancellationToken);
                return Results.Ok(await attachments.UploadAsync(id, mode!, name, buffer.ToArray(), cancellationToken));
            }
            catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
        });
        privateApi.MapGet("/api/conversations/{id}/attachments/{attachmentId:guid}", async (string id, Guid attachmentId, string? mode, HttpContext context, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
            var attachment = await attachments.FindAsync(id, mode!, attachmentId, cancellationToken);
            if (attachment is null) return Results.NotFound();
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(await attachments.ReadAsync(attachment, cancellationToken), "application/octet-stream", attachment.Info.Name);
        });
        privateApi.MapDelete("/api/conversations/{id}/attachments/{attachmentId:guid}", async (HttpContext context, string id, Guid attachmentId, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
        {
            if (!ConversationMode.IsValid(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
            if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
            var attachment = await attachments.FindAsync(id, mode!, attachmentId, cancellationToken);
            if (attachment is null) return Results.NotFound();
            if (await attachments.DeleteDraftAsync(attachment, cancellationToken)) return Results.NoContent();
            return Results.Conflict("The attachment is already part of a message.");
        });
    }
}
