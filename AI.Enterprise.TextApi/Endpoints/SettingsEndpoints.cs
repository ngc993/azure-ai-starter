using AI.Enterprise.Core;

namespace AI.Enterprise.TextApi;

internal static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/text/config", async (ChatSettingsService settings, CancellationToken cancellationToken) =>
            Results.Ok(await settings.GetAsync(cancellationToken)));
        var adminSettings = app.MapGroup("/api/admin/settings").RequireAuthorization("AgentAdmin");
        adminSettings.MapGet("/chat", async (HttpContext context, ChatSettingsService settings, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await settings.GetAsync(cancellationToken));
        });
        adminSettings.MapPut("/chat", async (UpdateChatSettingsRequest request, ChatSettingsService settings, CancellationToken cancellationToken) =>
            !ChatSettings.IsValid(request.MaxMessageLength)
                ? (IResult)Results.BadRequest("Maximum message length must be an integer between 64 and 100000.")
                : Results.Ok(await settings.UpdateAsync(request.MaxMessageLength, cancellationToken)));
    }
}
