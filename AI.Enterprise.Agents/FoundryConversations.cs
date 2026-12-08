using System.Data.Common;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net;
using System.Globalization;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AI.Enterprise.Agents;

public sealed record ConversationSummary(string Id, string Title, long CreatedAt);
public sealed record ConversationMessage(string Id, string Role, string Text);
public sealed record VoiceTranscriptMessage(string Role, string Text);
public sealed class FoundryRateLimitException(TimeSpan retryAfter) : Exception("Azure Foundry is temporarily rate limited.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed class FoundryConversations
{
    private const string Marker = "ai-enterprise-text";
    private const string VoiceMarker = "ai-enterprise-voice";
    private readonly HttpClient http = new();
    private readonly TokenCredential credential;
    private readonly Uri baseUri;
    private readonly IConfiguration configuration;
    private readonly ILogger<FoundryConversations> logger;

    public FoundryConversations(IConfiguration configuration, ILogger<FoundryConversations> logger)
    {
        this.configuration = configuration;
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        credential = configuration["Foundry:CredentialSource"] switch
        {
            "InteractiveBrowser" => new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions { TenantId = configuration["Foundry:TenantId"] }),
            null or "Default" => new DefaultAzureCredential(),
            var source => throw new InvalidOperationException($"Unsupported Foundry credential source: {source}.")
        };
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
    private static bool IsOurs(JsonElement conversation, string mode, bool voice = false) => conversation.TryGetProperty("metadata", out var metadata)
        && metadata.ValueKind == JsonValueKind.Object && metadata.TryGetProperty("application", out var marker) && marker.GetString() == (voice ? VoiceMarker : Marker)
        && metadata.TryGetProperty("mode", out var savedMode) && savedMode.GetString() == mode;
    private static ConversationSummary Summary(JsonElement item) => new(
        item.GetProperty("id").GetString()!,
        item.GetProperty("metadata").TryGetProperty("title", out var title) ? title.GetString() ?? "New conversation" : "New conversation",
        item.GetProperty("created_at").GetInt64());

    public async Task<ConversationSummary> CreateAsync(string title, string mode, CancellationToken cancellationToken, bool voice = false)
    {
        var trimmed = title.Trim();
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        var result = await SendAsync(HttpMethod.Post, "conversations", new { metadata = new { application = voice ? VoiceMarker : Marker, title = trimmed, mode } }, cancellationToken);
        return Summary(result);
    }

    public async Task<IReadOnlyList<ConversationSummary>> ListAsync(string mode, CancellationToken cancellationToken, bool voice = false)
    {
        var conversations = new List<ConversationSummary>();
        string? after = null;
        do
        {
            var path = "conversations?limit=100&order=desc" + (after is null ? "" : $"&after={Uri.EscapeDataString(after)}");
            var page = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
            foreach (var item in page.GetProperty("data").EnumerateArray()) if (IsOurs(item, mode, voice)) conversations.Add(Summary(item));
            after = page.TryGetProperty("has_more", out var more) && more.GetBoolean()
                ? page.GetProperty("last_id").GetString() : null;
        } while (after is not null);
        return conversations;
    }

    public async Task<bool> ExistsAsync(string id, string mode, CancellationToken cancellationToken, bool voice = false)
    {
        try { return IsOurs(await SendAsync(HttpMethod.Get, PathFor(id), null, cancellationToken), mode, voice); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { return false; }
    }

    public async Task<bool> DeleteAsync(string id, string mode, CancellationToken cancellationToken, bool voice = false)
    {
        if (!await ExistsAsync(id, mode, cancellationToken, voice)) return false;
        try
        {
            var result = await SendAsync(HttpMethod.Delete, PathFor(id), null, cancellationToken);
            if (!result.GetProperty("deleted").GetBoolean())
                throw new InvalidOperationException("Foundry did not delete the conversation.");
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
                var text = string.Concat(content.EnumerateArray().Where(part => part.TryGetProperty("text", out _)).Select(part => part.GetProperty("text").GetString()));
                if (!string.IsNullOrEmpty(text)) messages.Add(new(item.GetProperty("id").GetString()!, role.GetString()!, text));
            }
            after = page.TryGetProperty("has_more", out var more) && more.GetBoolean()
                ? page.GetProperty("last_id").GetString() : null;
        } while (after is not null);
        return messages;
    }

    internal Task<JsonElement> AddGreetingAsync(string id, string message, string reply, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, $"{PathFor(id)}/items", new { items = new object[] {
            new { type = "message", role = "user", content = message },
            new { type = "message", role = "assistant", content = reply }
        } }, cancellationToken);

    internal async Task<JsonElement> RespondAsync(string id, string model, string instructions, object input, string mode, bool useTools, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model, ["instructions"] = instructions, ["conversation"] = id, ["input"] = input,
            ["store"] = true, ["prompt_cache_key"] = $"ai-enterprise:{model}"
        };
        if (mode == "personal") body["tools"] = new object[] {
            new { type = "function", name = "get_daily_wellbeing_tip", description = "Get a general daily wellbeing tip from the personal MCP server.", parameters = new { type = "object", properties = new { }, required = Array.Empty<string>(), additionalProperties = false }, strict = true },
            new { type = "function", name = "search_web", description = "Search the public internet for current information.", parameters = new { type = "object", properties = new { query = new { type = "string" } }, required = new[] { "query" }, additionalProperties = false }, strict = true }
        };
        else if (useTools) body["tools"] = new object[] { new { type = "function", name = "get_utc_time", description = "Get the current date and time in UTC.", parameters = new { type = "object", properties = new { }, required = Array.Empty<string>(), additionalProperties = false }, strict = true } };
        var threshold = configuration.GetValue<int?>("Foundry:CompactionThreshold");
        if (threshold is > 0) body["context_management"] = new[] { new { type = "compaction", compact_threshold = threshold.Value } };
        var response = await SendAsync(HttpMethod.Post, "responses", body, cancellationToken);
        if (response.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            if (usage.TryGetProperty("input_tokens", out var inputTokens)) System.Diagnostics.Activity.Current?.SetTag("gen_ai.usage.input_tokens", inputTokens.GetInt64());
            if (usage.TryGetProperty("output_tokens", out var outputTokens)) System.Diagnostics.Activity.Current?.SetTag("gen_ai.usage.output_tokens", outputTokens.GetInt64());
            if (usage.TryGetProperty("input_tokens_details", out var details) && details.TryGetProperty("cached_tokens", out var cachedTokens))
                System.Diagnostics.Activity.Current?.SetTag("gen_ai.usage.cache_read.input_tokens", cachedTokens.GetInt64());
        }
        return response;
    }
}


