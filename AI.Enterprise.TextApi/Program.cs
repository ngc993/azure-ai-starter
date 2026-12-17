using Microsoft.AspNetCore.Authentication.JwtBearer;
using AI.Enterprise.Agents;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;
using System.Text.Json;
using System.Text;
using AI.Enterprise.TextApi;
using AI.Enterprise.Database.Configuration;
using AI.Enterprise.Database;
using AI.Enterprise.Toolbox;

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
app.MapGet("/api/agents", async (AgentStore store, CancellationToken cancellationToken) =>
    Results.Ok(await store.ListAsync(cancellationToken))).RequireAuthorization("AgentAdmin");
app.MapGet("/api/agents/available", async (HttpContext context, string? mode, AgentStore store, CancellationToken cancellationToken) =>
    !IsMode(mode) ? (IResult)Results.BadRequest("Mode must be work or personal.") : Results.Ok((await store.ListAsync(cancellationToken))
        .Where(agent => AgentEligibility.IsEligible(agent, mode, UserGroups(context)))
        .Select(agent => new { agent.Id, agent.Name, agent.Description, agent.Icon }))).RequireAuthorization("ProfileUser");
app.MapGet("/api/agents/admin-access", () => Results.NoContent()).RequireAuthorization("AgentAdmin");
app.MapGet("/api/agents/deployments", (IConfiguration configuration) => Results.Ok(AgentDeployments(configuration))).RequireAuthorization("AgentAdmin");
app.MapGet("/api/agents/mcp-tools", (ToolRegistry registry) => Results.Ok(
    registry.GetAgentMcpTools(ConversationMode.Work).Concat(registry.GetAgentMcpTools(ConversationMode.Personal))
        .DistinctBy(tool => tool.Name).OrderBy(tool => tool.Name)
        .Select(tool => new
        {
            tool.Name, tool.Description,
            Modes = tool.AllowedModes.Where(mode => ToolPolicy.IsAllowed(mode, tool.Name)).Order().ToArray()
        }))).RequireAuthorization("AgentAdmin");
app.MapPut("/api/agents/{id}", async (string id, UpdateAgentRequest request, AgentStore store, IConfiguration configuration, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.SystemPrompt) ||
        string.IsNullOrWhiteSpace(request.DeploymentName))
    {
        return (IResult)Results.BadRequest("Name, description, system prompt, and deployment name are required.");
    }

    var deployments = AgentDeployments(configuration);
    if (deployments.Length == 0)
        return Results.Problem("No agent model deployments are configured by the host.", statusCode: StatusCodes.Status503ServiceUnavailable);
    if (!deployments.Contains(request.DeploymentName, StringComparer.Ordinal))
        return Results.BadRequest("The selected model deployment is not available for agents.");
    if (request.Icon is not null && !AgentIcons.IsValid(request.Icon))
        return Results.BadRequest("The selected agent icon is not supported.");
    var existingAgent = await store.GetAsync(id, cancellationToken);
    if (existingAgent is null) return Results.NotFound();
    if (request.Mode is not null && !AgentConfigurationRules.IsModeAllowed(existingAgent.Kind, request.Mode))
        return Results.BadRequest("Specialists must belong to work or personal; the router is shared by both modes.");
    if (!AgentAccess.IsValid(request.Access ?? existingAgent.Access, request.AllowedGroupIds ?? existingAgent.AllowedGroupIds))
        return Results.BadRequest("Select all users or provide up to 100 valid Microsoft Entra group object IDs.");

    try { return await store.UpdateAsync(id, request, cancellationToken) ? (IResult)Results.NoContent() : Results.NotFound(); }
    catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
    catch (AgentConcurrencyException ex) { return Results.Conflict(ex.Message); }
}).RequireAuthorization("AgentAdmin");
var privateApi = app.MapGroup("").RequireAuthorization("ProfileUser");
privateApi.MapGet("/api/conversations", async (HttpContext context, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
    IsMode(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, Owner(context), cancellationToken)) : Results.BadRequest("Mode must be work or personal."));
privateApi.MapGet("/api/conversations/voice", async (HttpContext context, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
    IsMode(mode) ? (IResult)Results.Ok(await conversations.ListAsync(mode!, Owner(context), cancellationToken, voice: true)) : Results.BadRequest("Mode must be work or personal."));
privateApi.MapPost("/api/conversations/voice", async (HttpContext context, CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || !IsMode(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, Owner(context), cancellationToken, voice: true));
});
privateApi.MapGet("/api/conversations/voice/{id}/messages", async (HttpContext context, string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.Ok(await conversations.MessagesAsync(id, cancellationToken));
});
privateApi.MapPost("/api/conversations/voice/{id}/messages", async (HttpContext context, string id, string? mode, VoiceTranscriptMessage[] messages, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (messages.Length is < 1 or > 20 || messages.Any(message => message is null || message.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 20_000))
        return (IResult)Results.BadRequest("One to twenty text messages are required.");
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return Results.NotFound();
    await conversations.AppendVoiceMessagesAsync(id, messages, cancellationToken);
    return Results.NoContent();
});
privateApi.MapDelete("/api/conversations/voice/{id}", async (HttpContext context, string id, string? mode, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.DeleteAsync(id, mode!, Owner(context), cancellationToken, voice: true)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
privateApi.MapPost("/api/conversations", async (HttpContext context, CreateConversationRequest request, FoundryConversations conversations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || !IsMode(request.Mode)) return (IResult)Results.BadRequest("Title and a valid mode are required.");
    return Results.Ok(await conversations.CreateAsync(request.Title, request.Mode!, Owner(context), cancellationToken));
});
privateApi.MapGet("/api/conversations/{id}/messages", async (HttpContext context, string id, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return (IResult)Results.NotFound();
    var messages = await conversations.MessagesAsync(id, cancellationToken);
    var files = await attachments.ForConversationAsync(id, mode!, cancellationToken);
    return Results.Ok(messages.Select(message => new { message.Id, message.Role, message.Text, message.Metadata, Attachments = files.GetValueOrDefault(message.Id) ?? [] }));
});
privateApi.MapDelete("/api/conversations/{id}", async (HttpContext context, string id, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
    await attachments.DeleteConversationAsync(id, mode!, cancellationToken);
    if (!await conversations.DeleteAsync(id, mode!, Owner(context), cancellationToken)) return (IResult)Results.NotFound();
    return Results.NoContent();
});
privateApi.MapPost("/api/conversations/{id}/attachments", async (HttpContext context, string id, string? mode, HttpRequest request, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode) || !request.HasFormContentType) return (IResult)Results.BadRequest("A valid mode and multipart file are required.");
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
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
    var attachment = await attachments.FindAsync(id, mode!, attachmentId, cancellationToken);
    if (attachment is null) return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    return Results.File(await attachments.ReadAsync(attachment, cancellationToken), "application/octet-stream", attachment.Info.Name);
});
privateApi.MapDelete("/api/conversations/{id}/attachments/{attachmentId:guid}", async (HttpContext context, string id, Guid attachmentId, string? mode, FoundryConversations conversations, AttachmentStore attachments, CancellationToken cancellationToken) =>
{
    if (!IsMode(mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
    if (!await conversations.ExistsAsync(id, mode!, Owner(context), cancellationToken)) return Results.NotFound();
    var attachment = await attachments.FindAsync(id, mode!, attachmentId, cancellationToken);
    if (attachment is null) return Results.NotFound();
    if (await attachments.DeleteDraftAsync(attachment, cancellationToken)) return Results.NoContent();
    return Results.Conflict("The attachment is already part of a message.");
});
privateApi.MapPost("/api/text", async (HttpContext context, ChatRequest request, AgentRunner agent, FoundryConversations conversations, ChatSettingsService settings, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.ConversationId))
        return (IResult)Results.BadRequest("Message and conversation ID are required.");
    var maxMessageLength = (await settings.GetAsync(cancellationToken)).MaxMessageLength;
    if (request.Message.Length > maxMessageLength) return Results.BadRequest($"Message exceeds the {maxMessageLength} character limit.");
    if (!IsMode(request.Mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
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
    if (!IsMode(request.Mode)) return (IResult)Results.BadRequest("Mode must be work or personal.");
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
app.Run();

static bool IsMode(string? mode) => ConversationMode.IsValid(mode);

static HashSet<Guid> UserGroups(HttpContext context)
{
    if (context.User.HasClaim(claim => claim.Type == "_claim_names" || claim.Type == "hasgroups")) return [];
    return context.User.FindAll("groups")
        .Select(claim => Guid.TryParse(claim.Value, out var id) ? (Guid?)id : null)
        .Where(id => id.HasValue).Select(id => id!.Value).ToHashSet();
}

static ConversationOwner Owner(HttpContext context)
{
    var tenant = Guid.Parse(context.User.FindFirst("tid")!.Value);
    var user = Guid.Parse(context.User.FindFirst("oid")!.Value);
    return new ConversationOwner(tenant, user);
}

static string[] AgentDeployments(IConfiguration configuration) => configuration.GetSection("AgentDeployments").GetChildren()
    .Select(section => section.Value)
    .Where(name => !string.IsNullOrWhiteSpace(name))
    .Select(name => name!)
    .Distinct(StringComparer.Ordinal)
    .ToArray();
