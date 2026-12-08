using System.Net.WebSockets;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using Azure.Core;
using Azure.Identity;

namespace AI.Enterprise.VoiceApi;

internal static class TranscriptionWebSocket
{
    public static async Task HandleAsync(HttpContext context, IConfiguration configuration, TokenCredential credential, ILoggerFactory loggerFactory)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        var logger = loggerFactory.CreateLogger("TranscriptionWebSocket");
        var connectionString = configuration.GetConnectionString("mai-transcribe-2-streaming");
        Uri? endpoint = null;
        string? deployment = null;
        try
        {
            var connection = new DbConnectionStringBuilder { ConnectionString = connectionString ?? "" };
            if (connection.TryGetValue("EndpointAIInference", out var endpointValue) &&
                Uri.TryCreate(endpointValue?.ToString(), UriKind.Absolute, out var inferenceEndpoint) &&
                inferenceEndpoint.Scheme == Uri.UriSchemeHttps &&
                (inferenceEndpoint.AbsolutePath == "/models" || inferenceEndpoint.AbsolutePath == "/models/" || inferenceEndpoint.AbsolutePath == "/") &&
                string.IsNullOrEmpty(inferenceEndpoint.UserInfo) && string.IsNullOrEmpty(inferenceEndpoint.Query) && string.IsNullOrEmpty(inferenceEndpoint.Fragment))
                endpoint = new UriBuilder(inferenceEndpoint) { Path = "/" }.Uri;
            if (connection.TryGetValue("Deployment", out var deploymentValue)) deployment = deploymentValue?.ToString();
        }
        catch (ArgumentException) { }
        if (endpoint is null || string.IsNullOrWhiteSpace(deployment))
        {
            logger.LogWarning("The Aspire transcription deployment connection is missing or invalid.");
            context.Response.StatusCode = 503;
            return;
        }

        using var upstream = new ClientWebSocket();
        upstream.Options.CollectHttpResponseDetails = true;
        try
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext(["https://ai.azure.com/.default"]), context.RequestAborted);
            upstream.Options.SetRequestHeader("Authorization", $"Bearer {token.Token}");
            var uri = new UriBuilder(endpoint) { Scheme = "wss", Path = "/mai/v1/realtime", Query = "intent=transcription" }.Uri;
            await upstream.ConnectAsync(uri, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { return; }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException or AuthenticationFailedException or ArgumentException)
        {
            logger.LogWarning("Could not connect to MAI transcription ({ErrorType}, upstream HTTP status {StatusCode}).", exception.GetType().Name, (int)upstream.HttpStatusCode);
            context.Response.StatusCode = 502;
            return;
        }

        using var downstream = await context.WebSockets.AcceptWebSocketAsync();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var toUpstream = RelayAsync(downstream, upstream, cancellation.Token, deployment);
        var toDownstream = RelayAsync(upstream, downstream, cancellation.Token);
        try { await await Task.WhenAny(toUpstream, toDownstream); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception) when (exception is WebSocketException or InvalidDataException or JsonException)
        {
            logger.LogWarning("MAI transcription connection ended ({ErrorType}).", exception.GetType().Name);
        }
        finally
        {
            await cancellation.CancelAsync();
            upstream.Abort();
            downstream.Abort();
            try { await Task.WhenAll(toUpstream, toDownstream); }
            catch (Exception exception) when (exception is OperationCanceledException or WebSocketException or InvalidDataException or JsonException) { }
        }
    }

    private static async Task RelayAsync(WebSocket source, WebSocket destination, CancellationToken cancellationToken, string? deployment = null)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (!cancellationToken.IsCancellationRequested)
        {
            var result = await source.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) return;
            if (message.Length + result.Count > 2 * 1024 * 1024) throw new InvalidDataException("Transcription message is too large.");
            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage) continue;
            var payload = message.ToArray();
            message.SetLength(0);
            if (deployment is not null && result.MessageType == WebSocketMessageType.Text)
            {
                var node = JsonNode.Parse(payload);
                if (node?["type"]?.GetValue<string>() == "session.update" && node["session"]?["audio"]?["input"] is JsonObject input)
                {
                    input["transcription"] = new JsonObject { ["model"] = deployment };
                    payload = JsonSerializer.SerializeToUtf8Bytes(node);
                }
            }
            await destination.SendAsync(new ArraySegment<byte>(payload), result.MessageType, true, cancellationToken);
        }
    }
}
