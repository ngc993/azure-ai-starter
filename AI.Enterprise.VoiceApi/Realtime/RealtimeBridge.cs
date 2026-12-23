using System.Collections.Concurrent;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AI.Enterprise.VoiceApi;

internal sealed class RealtimeBridge(WebSocket upstream, WebSocket downstream, ToolRegistry registry, IToolExecutor executor, string mode, ILogger logger, CancellationToken cancellationToken) : IAsyncDisposable
{
    private const int MaxMessageSize = 2 * 1024 * 1024;
    private readonly SemaphoreSlim upstreamSend = new(1, 1);
    private readonly ConcurrentBag<Task> toolTasks = [];
    private long turn;
    private readonly ToolContext toolContext = new(mode, "voice");

    public Task FromClientAsync() => RelayAsync(downstream, upstream, true);
    public Task FromModelAsync() => RelayAsync(upstream, downstream, false);

    private async Task RelayAsync(WebSocket source, WebSocket destination, bool fromClient)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (!cancellationToken.IsCancellationRequested)
        {
            var result = await source.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (destination.State == WebSocketState.Open)
                {
                    if (fromClient) await upstreamSend.WaitAsync(cancellationToken);
                    try { await destination.CloseOutputAsync(result.CloseStatus ?? WebSocketCloseStatus.NormalClosure, result.CloseStatusDescription, cancellationToken); }
                    finally { if (fromClient) upstreamSend.Release(); }
                }
                if (source.State == WebSocketState.CloseReceived)
                {
                    if (!fromClient) await upstreamSend.WaitAsync(cancellationToken);
                    try { await source.CloseOutputAsync(result.CloseStatus ?? WebSocketCloseStatus.NormalClosure, result.CloseStatusDescription, cancellationToken); }
                    finally { if (!fromClient) upstreamSend.Release(); }
                }
                return;
            }

            if (message.Length + result.Count > MaxMessageSize) throw new InvalidDataException("Realtime message is too large.");
            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage) continue;
            var bytes = message.ToArray();
            message.SetLength(0);
            if (result.MessageType == WebSocketMessageType.Text)
            {
                if (fromClient) bytes = ConfigureClientEvent(bytes);
                else ProcessModelEvent(bytes);
            }
            if (fromClient) await SendUpstreamAsync(bytes, result.MessageType);
            else await destination.SendAsync(new ArraySegment<byte>(bytes), result.MessageType, true, cancellationToken);
        }
    }

    private byte[] ConfigureClientEvent(byte[] bytes)
    {
        var node = JsonNode.Parse(bytes) ?? throw new InvalidDataException("Invalid client event.");
        var type = node["type"]?.GetValue<string>();
        if (type is not ("session.update" or "input_audio_buffer.append" or "input_audio_buffer.clear" or "conversation.item.truncate" or "conversation.item.create"))
            throw new InvalidDataException("Unsupported client event.");
        if (type == "conversation.item.create")
        {
            var item = node["item"];
            if (item?["type"]?.GetValue<string>() != "message" || item["role"]?.GetValue<string>() is not ("user" or "assistant") || item["content"] is not JsonArray content ||
                content.Count != 1 || content[0]?["type"]?.GetValue<string>() != (item["role"]?.GetValue<string>() == "user" ? "input_text" : "output_text") || content[0]?["text"]?.GetValue<string>() is not { Length: > 0 and <= 20000 })
                throw new InvalidDataException("Invalid conversation item.");
        }
        if (type != "session.update") return bytes;
        if (node["session"] is not JsonObject session) throw new InvalidDataException("Invalid session update.");
        session["instructions"] = mode == "work"
            ? "Use only information returned by company tools to answer. Do not rely on model knowledge or search the web. If the tools cannot answer, say so."
            : "Use web search for current information or when the user asks you to search. If search is unavailable, say so and do not claim to have searched. Never access company tools.";
        session["tools"] = JsonSerializer.SerializeToNode(registry.GetAvailable(toolContext).Select(tool => new
        {
            type = "function", name = tool.Name, description = tool.Description, parameters = tool.ArgumentSchema
        }));
        session["tool_choice"] = "auto";
        return JsonSerializer.SerializeToUtf8Bytes(node);
    }

    private void ProcessModelEvent(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var type)) return;
        if (type.GetString() == "input_audio_buffer.speech_started")
        {
            Interlocked.Increment(ref turn);
            return;
        }
        if (type.GetString() != "response.done" || !root.TryGetProperty("response", out var response) ||
            !response.TryGetProperty("status", out var status) || status.GetString() != "completed" ||
            !response.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array) return;

        var calls = new List<(string Name, string Id, string Arguments)>();
        foreach (var item in output.EnumerateArray())
        {
            if (item.TryGetProperty("type", out var itemType) && itemType.GetString() == "function_call" &&
                item.TryGetProperty("name", out var name) && item.TryGetProperty("call_id", out var callId) &&
                item.TryGetProperty("arguments", out var arguments))
                calls.Add((name.GetString() ?? "", callId.GetString() ?? "", arguments.GetString() ?? ""));
        }
        if (calls.Count > 0) toolTasks.Add(HandleToolsAsync(calls, Interlocked.Read(ref turn)));
    }

    private async Task HandleToolsAsync(List<(string Name, string Id, string Arguments)> calls, long originatingTurn)
    {
        try
        {
            foreach (var call in calls)
            {
                var result = await CallToolAsync(call.Name, call.Arguments);
                var output = JsonSerializer.SerializeToUtf8Bytes(new { type = "conversation.item.create", item = new { type = "function_call_output", call_id = call.Id, output = result } });
                await SendUpstreamAsync(output, WebSocketMessageType.Text);
            }
            await upstreamSend.WaitAsync(cancellationToken);
            try
            {
                if (originatingTurn == Interlocked.Read(ref turn))
                    await upstream.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{\"type\":\"response.create\"}")), WebSocketMessageType.Text, true, cancellationToken);
            }
            finally { upstreamSend.Release(); }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            logger.LogWarning("Unable to return realtime tool result ({ErrorType}).", exception.GetType().Name);
        }
    }

    private async Task<string> CallToolAsync(string name, string arguments) =>
        (await executor.ExecuteAsync(name, arguments, toolContext, cancellationToken)).Output;
    private async Task SendUpstreamAsync(byte[] bytes, WebSocketMessageType type)
    {
        await upstreamSend.WaitAsync(cancellationToken);
        try { await upstream.SendAsync(new ArraySegment<byte>(bytes), type, true, cancellationToken); }
        finally { upstreamSend.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(toolTasks);
        upstreamSend.Dispose();
    }
}
