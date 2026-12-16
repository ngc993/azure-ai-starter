using System.Data.Common;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net;
using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using AI.Enterprise.Core;
using Azure.Core;
using AI.Enterprise.Agents.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AI.Enterprise.Agents;

public sealed record VoiceTranscriptMessage(string Role, string Text);
public sealed class FoundryRateLimitException(TimeSpan retryAfter) : Exception("Azure Foundry is temporarily rate limited.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
public sealed class FoundryResponseException(string message) : Exception(message);

public sealed class FoundryConversations
{
    private const string Marker = "ai-enterprise-text";
    private const string VoiceMarker = "ai-enterprise-voice";
    private readonly HttpClient http = new();
    private readonly TokenCredential credential;
    private readonly Uri baseUri;
    private readonly IConfiguration configuration;
    private readonly ILogger<FoundryConversations> logger;
    private readonly MessageMetadataStore metadataStore;

    public FoundryConversations(IConfiguration configuration, ILogger<FoundryConversations> logger, MessageMetadataStore metadataStore, TokenCredential credential)
    {
        this.configuration = configuration;
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.metadataStore = metadataStore;
        this.credential = credential;
        var connection = new DbConnectionStringBuilder { ConnectionString = configuration.GetConnectionString("ai-enterprise")
            ?? throw new InvalidOperationException("The Foundry project connection is not configured.") };
        var endpoint = connection["Endpoint"]?.ToString() ?? throw new InvalidOperationException("The Foundry project endpoint is not configured.");
        baseUri = new Uri($"{endpoint.TrimEnd('/')}/openai/v1/");
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        const int maxRetries = 2;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, new Uri(baseUri, path));
            var token = await credential.GetTokenAsync(new TokenRequestContext(["https://ai.azure.com/.default"]), cancellationToken);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = RetryDelay(response, attempt);
                logger?.LogWarning("Foundry rate limited {Operation}; attempt {Attempt}; retry after {RetryAfterMs} ms.",
                    path.Split('?')[0].StartsWith("responses", StringComparison.Ordinal) ? "responses" : "conversations",
                    attempt + 1, delay.TotalMilliseconds);
                if (attempt >= maxRetries || delay > TimeSpan.FromSeconds(15))
                    throw new FoundryRateLimitException(delay);
                await Task.Delay(delay, cancellationToken);
                continue;
            }
            response.EnsureSuccessStatusCode();
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return document.RootElement.Clone();
        }
    }

    private static TimeSpan RetryDelay(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.TryGetValues("retry-after-ms", out var values) &&
            double.TryParse(values.FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out var milliseconds) &&
            double.IsFinite(milliseconds) && milliseconds >= 0 && milliseconds <= TimeSpan.MaxValue.TotalMilliseconds)
            return TimeSpan.FromMilliseconds(milliseconds);
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta && delta > TimeSpan.Zero) return delta;
        if (retryAfter?.Date is { } date && date > DateTimeOffset.UtcNow) return date - DateTimeOffset.UtcNow;
        return TimeSpan.FromMilliseconds(1000 * Math.Pow(2, attempt) + Random.Shared.Next(0, 1000));
    }

    private static string PathFor(string id) => $"conversations/{Uri.EscapeDataString(id)}";
    private static string OwnerKey(ConversationOwner owner) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{owner.TenantId:N}:{owner.UserId:N}"))).ToLowerInvariant();
    private static bool IsOurs(JsonElement conversation, string mode, string owner, bool voice = false) => conversation.TryGetProperty("metadata", out var metadata)
        && metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("application", out var marker) && marker.GetString() == (voice ? VoiceMarker : Marker)
        && metadata.TryGetProperty("mode", out var savedMode) && savedMode.GetString() == mode
        && metadata.TryGetProperty("owner", out var savedOwner) && savedOwner.ValueKind == JsonValueKind.String && savedOwner.GetString() == owner;
    private static ConversationSummary Summary(JsonElement item) => new(
        item.GetProperty("id").GetString()!,
        item.GetProperty("metadata").TryGetProperty("title", out var title) ? title.GetString() ?? "New conversation" : "New conversation",
        item.GetProperty("created_at").GetInt64());

    public async Task<ConversationSummary> CreateAsync(string title, string mode, ConversationOwner owner, CancellationToken cancellationToken, bool voice = false)
    {
        var trimmed = title.Trim();
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        var result = await SendAsync(HttpMethod.Post, "conversations", new { metadata = new { application = voice ? VoiceMarker : Marker, title = trimmed, mode, owner = OwnerKey(owner) } }, cancellationToken);
        return Summary(result);
    }

    public async Task<IReadOnlyList<ConversationSummary>> ListAsync(string mode, ConversationOwner owner, CancellationToken cancellationToken, bool voice = false)
    {
        var conversations = new List<ConversationSummary>();
        var ownerKey = OwnerKey(owner);
        string? after = null;
        do
        {
            var path = "conversations?limit=100&order=desc" + (after is null ? "" : $"&after={Uri.EscapeDataString(after)}");
            var page = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
            foreach (var item in page.GetProperty("data").EnumerateArray()) if (IsOurs(item, mode, ownerKey, voice)) conversations.Add(Summary(item));
            after = page.TryGetProperty("has_more", out var more) && more.GetBoolean()
                ? page.GetProperty("last_id").GetString() : null;
        } while (after is not null);
        return conversations;
    }

    public async Task<bool> ExistsAsync(string id, string mode, ConversationOwner owner, CancellationToken cancellationToken, bool voice = false)
    {
        try { return IsOurs(await SendAsync(HttpMethod.Get, PathFor(id), null, cancellationToken), mode, OwnerKey(owner), voice); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return false; }
    }

    public async Task<bool> DeleteAsync(string id, string mode, ConversationOwner owner, CancellationToken cancellationToken, bool voice = false)
    {
        if (!await ExistsAsync(id, mode, owner, cancellationToken, voice)) return false;
        try
        {
            var result = await SendAsync(HttpMethod.Delete, PathFor(id), null, cancellationToken);
            if (!result.GetProperty("deleted").GetBoolean())
                throw new InvalidOperationException("Foundry did not delete the conversation.");
            if (!voice) await metadataStore.DeleteAsync(id, cancellationToken);
            return true;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return false; }
    }

    public async Task AppendVoiceMessagesAsync(string id, IReadOnlyList<VoiceTranscriptMessage> messages, CancellationToken cancellationToken)
    {
        var items = messages.Select(message => new { type = "message", role = message.Role, content = message.Text }).ToArray();
        await SendAsync(HttpMethod.Post, $"{PathFor(id)}/items", new { items }, cancellationToken);
    }

    public async Task<IReadOnlyList<ConversationMessage>> MessagesAsync(string id, CancellationToken cancellationToken)
    {
        var messages = new List<ConversationMessage>();
        string? after = null;
        do
        {
            var path = $"{PathFor(id)}/items?limit=100&order=asc" + (after is null ? "" : $"&after={Uri.EscapeDataString(after)}");
            var page = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
            foreach (var item in page.GetProperty("data").EnumerateArray())
            {
                if (!item.TryGetProperty("type", out var type) || type.GetString() != "message" ||
                    !item.TryGetProperty("role", out var role) || role.GetString() is not ("user" or "assistant") ||
                    !item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                var textParts = content.EnumerateArray().Where(part => part.TryGetProperty("text", out _)).Select(part => part.GetProperty("text").GetString());
                var text = role.GetString() == "user" ? textParts.FirstOrDefault() : FormatAssistantContent(content);
                if (!string.IsNullOrEmpty(text)) messages.Add(new(item.GetProperty("id").GetString()!, role.GetString()!, text));
            }
            after = page.TryGetProperty("has_more", out var more) && more.GetBoolean()
                ? page.GetProperty("last_id").GetString() : null;
        } while (after is not null);
        var metadata = await metadataStore.ListAsync(id, cancellationToken);
        return messages.Select(message => message.Role == "assistant" && metadata.TryGetValue(message.Id, out var details)
            ? message with { Metadata = details } : message).ToList();
    }

    internal static string FormatAssistantContent(JsonElement content)
    {
        var parts = content.EnumerateArray().Where(part => part.TryGetProperty("text", out _)).ToArray();
        var text = string.Concat(parts.Select(part => part.GetProperty("text").GetString()));
        var urls = new List<string>();
        foreach (var part in parts)
        {
            if (!part.TryGetProperty("annotations", out var annotations) || annotations.ValueKind != JsonValueKind.Array) continue;
            foreach (var annotation in annotations.EnumerateArray())
            {
                if (!annotation.TryGetProperty("type", out var type) || type.GetString() != "url_citation" ||
                    !annotation.TryGetProperty("url", out var value) || value.ValueKind != JsonValueKind.String ||
                    !Uri.TryCreate(value.GetString(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) continue;
                var url = uri.AbsoluteUri.Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal);
                if (!urls.Contains(url, StringComparer.Ordinal)) urls.Add(url);
            }
        }
        if (urls.Count > 0) text += "\n\nSources: " + string.Join(" · ", urls.Select((url, index) => $"[Source {index + 1}]({url})"));
        return text;
    }

    internal Task<JsonElement> AddGreetingAsync(string id, string message, string reply, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, $"{PathFor(id)}/items", new { items = new object[] {
            new { type = "message", role = "user", content = message },
            new { type = "message", role = "assistant", content = reply }
        } }, cancellationToken);

    internal Task<JsonElement> AddUserMessageAsync(string id, IReadOnlyList<object> content, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, $"{PathFor(id)}/items", new { items = new[] { new { type = "message", role = "user", content } } }, cancellationToken);

}
