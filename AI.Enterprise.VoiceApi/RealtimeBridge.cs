using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AI.Enterprise.VoiceApi;

internal sealed class RealtimeBridge(WebSocket upstream, WebSocket downstream, IConfiguration configuration, ILogger logger, CancellationToken cancellationToken) : IAsyncDisposable
{
    private const int MaxMessageSize = 2 * 1024 * 1024;
    private readonly SemaphoreSlim upstreamSend = new(1, 1);
    private readonly ConcurrentBag<Task> toolTasks = [];
    private long turn;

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
                if (fromClient) bytes = ConfigureTools(bytes);
                else ProcessModelEvent(bytes);
            }
            if (fromClient) await SendUpstreamAsync(bytes, result.MessageType);
            else await destination.SendAsync(new ArraySegment<byte>(bytes), result.MessageType, true, cancellationToken);
        }
    }

    private static byte[] ConfigureTools(byte[] bytes)
    {
        var node = JsonNode.Parse(bytes);
        if (node?["type"]?.GetValue<string>() != "session.update" || node["session"] is not JsonObject session) return bytes;
        session["tools"] = JsonNode.Parse("""
            [{"type":"function","name":"get_utc_time","description":"Get the current date and time in UTC using the MCP server.","parameters":{"type":"object","properties":{},"additionalProperties":false}}]
            """);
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

    private async Task<string> CallToolAsync(string name, string arguments)
    {
        using var activity = VoiceTelemetry.Source.StartActivity("voice.realtime.tool", ActivityKind.Client);
        var started = Stopwatch.GetTimestamp();
        var outcome = "success";
        try
        {
            if (name != "get_utc_time") throw new InvalidOperationException("Unknown tool.");
            using var json = JsonDocument.Parse(arguments);
            if (json.RootElement.ValueKind != JsonValueKind.Object || json.RootElement.EnumerateObject().Any())
                throw new InvalidOperationException("Invalid tool arguments.");
            var endpoint = configuration["MCP_URL"] ?? throw new InvalidOperationException("MCP_URL is not configured.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var transport = new HttpClientTransport(new() { Endpoint = new Uri($"{endpoint.TrimEnd('/')}/mcp") });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            var result = await client.CallToolAsync(name, cancellationToken: timeout.Token);
            if (result.IsError is true) throw new InvalidOperationException("MCP tool failed.");
            return result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? throw new InvalidOperationException("MCP response is empty.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "cancelled"; throw; }
        catch (Exception exception)
        {
            outcome = "error";
            activity?.SetStatus(ActivityStatusCode.Error, "Tool call failed");
            logger.LogWarning("Realtime MCP tool failed ({ErrorType}).", exception.GetType().Name);
            return "The requested tool is unavailable.";
        }
        finally
        {
            VoiceTelemetry.ToolCalls.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
            VoiceTelemetry.ToolDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("outcome", outcome));
        }
    }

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
