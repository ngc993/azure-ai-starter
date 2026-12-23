namespace AI.Enterprise.TextApi;

internal static class IdentityEndpoints
{
    public static void MapIdentityEndpoints(this WebApplication app, string? identityAudience, string adminScope)
    {
        app.MapGet("/api/identity/config", (IConfiguration configuration, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var clientId = configuration["Identity:Web:ClientId"];
            var tenant = configuration["Identity:Web:TenantId"];
            var scope = configuration["Identity:ApiScope"];
            if (string.IsNullOrWhiteSpace(scope) && Guid.TryParse(identityAudience, out _))
                scope = $"api://{identityAudience}/{adminScope}";
            return Results.Ok(new { ClientId = clientId, TenantId = tenant, ApiScope = scope });
        });
    }
}
