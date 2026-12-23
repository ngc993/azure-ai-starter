using AI.Enterprise.Core;
using static AI.Enterprise.TextApi.RequestIdentity;

namespace AI.Enterprise.TextApi;

internal static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this WebApplication app)
    {
        app.MapGet("/api/profile/photo", async (HttpContext context, ProfilePhotoStore photos, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            var photo = await photos.ReadAsync(context.User, cancellationToken);
            return photo is null ? (IResult)Results.NotFound() : Results.File(photo.Value.Bytes, photo.Value.ContentType);
        }).RequireAuthorization("ProfileUser");
        app.MapGet("/api/profile/preferences", async (HttpContext context, IUserPreferencesRepository preferences, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            var owner = Owner(context);
            return Results.Ok(await preferences.GetAsync(owner.TenantId, owner.UserId, cancellationToken));
        }).RequireAuthorization("ProfileUser");
        app.MapPatch("/api/profile/preferences", async (HttpContext context, UpdateUserPreferencesRequest request, IUserPreferencesRepository preferences, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            if (!request.IsValid()) return (IResult)Results.BadRequest("Supply defaultMode (work or personal), motion (system, full or reduced), or both.");
            var owner = Owner(context);
            return Results.Ok(await preferences.UpdateAsync(owner.TenantId, owner.UserId, request, cancellationToken));
        }).RequireAuthorization("ProfileUser");
        app.MapPut("/api/profile/photo", async (HttpContext context, ProfilePhotoStore photos, CancellationToken cancellationToken) =>
        {
            if (context.Request.ContentLength is > ProfilePhotoStore.MaxBytes) return (IResult)Results.BadRequest("The image must be no larger than 2 MB.");
            using var data = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await context.Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (data.Length + read > ProfilePhotoStore.MaxBytes) return Results.BadRequest("The image must be no larger than 2 MB.");
                await data.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            try { await photos.SaveAsync(context.User, data.ToArray(), cancellationToken); }
            catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
            return Results.NoContent();
        }).RequireAuthorization("ProfileUser");
        app.MapDelete("/api/profile/photo", async (HttpContext context, ProfilePhotoStore photos, CancellationToken cancellationToken) =>
        {
            await photos.DeleteAsync(context.User, cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization("ProfileUser");
    }
}
