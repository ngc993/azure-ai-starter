using Microsoft.AspNetCore.Authentication.JwtBearer;
using AI.Enterprise.Agents;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;
using AI.Enterprise.TextApi;
using AI.Enterprise.Database.Configuration;
using AI.Enterprise.Database;

var builder = WebApplication.CreateBuilder(args);
var azureCredential = builder.AddApplicationAzureCredential();

builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("agentdb");
await builder.AddDatabaseApplicationConfigurationAsync();
builder.Services.AddEnterpriseDatabase();
builder.AddRedisClient("agentcache");
builder.AddAzureBlobServiceClient("attachments", configureSettings: settings => settings.Credential = azureCredential);
builder.Services.AddAgentServices();
builder.Services.AddSingleton<AttachmentStore>();
builder.Services.AddSingleton<ProfilePhotoStore>();
builder.Services.AddSingleton<ChatSettingsService>();

var identityTenant = builder.Configuration["AzureAd:TenantId"] ?? builder.Configuration["Identity:TenantId"];
var identityAudience = builder.Configuration["AzureAd:ClientId"] ?? builder.Configuration["Identity:Audience"];
Guid? adminGroup = null;
var adminScope = builder.Configuration["Identity:RequiredScope"] ?? "access_as_user";
var identityReady = Guid.TryParse(identityTenant, out _) &&
    !string.IsNullOrWhiteSpace(identityAudience) && !string.IsNullOrWhiteSpace(adminScope);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    if (identityReady)
    {
        options.Authority = $"https://login.microsoftonline.com/{identityTenant}/v2.0";
        options.Audience = identityAudience;
    }
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            if (!identityReady) context.NoResult();
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ProfileUser", policy => policy.RequireAuthenticatedUser().RequireAssertion(context => identityReady &&
        Guid.TryParse(context.User.FindFirst("oid")?.Value, out _) &&
        Guid.TryParse(context.User.FindFirst("tid")?.Value, out var tenant) && tenant == Guid.Parse(identityTenant!) &&
        context.User.FindAll("scp").Any(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(adminScope, StringComparer.Ordinal))));
    options.AddPolicy("AgentAdmin", policy => policy.RequireAuthenticatedUser().RequireAssertion(context => identityReady &&
        adminGroup is not null &&
        context.User.FindAll("groups").Any(claim => Guid.TryParse(claim.Value, out var group) && group == adminGroup.Value) &&
        context.User.FindAll("scp").Any(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(adminScope, StringComparer.Ordinal))));
});

var app = builder.Build();
adminGroup = await AdminGroupConfiguration.LoadAsync(builder.Configuration, azureCredential, app.Logger);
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
if (!identityReady) app.Logger.LogWarning("Agent administration is disabled because Identity configuration is incomplete.");
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/conversations") || context.Request.Path.StartsWithSegments("/api/text"))
        context.Response.Headers.CacheControl = "private, no-store";
    await next(context);
});
await app.Services.GetRequiredService<AgentStore>().InitializeAsync();
app.MapDefaultEndpoints();
app.MapIdentityEndpoints(identityAudience, adminScope);
app.MapSettingsEndpoints();
app.MapProfileEndpoints();
app.MapAgentEndpoints();
app.MapConversationEndpoints();
app.MapAttachmentEndpoints();
app.MapTextEndpoints();
app.Run();
