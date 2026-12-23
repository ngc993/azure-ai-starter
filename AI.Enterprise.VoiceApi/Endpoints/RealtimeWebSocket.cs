using System.Net.WebSockets;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using System.Data.Common;
using Azure.Core;
using Azure.Identity;
using System.Diagnostics;

namespace AI.Enterprise.VoiceApi;

internal static class RealtimeWebSocket
{
    public static async Task HandleAsync(HttpContext context, IConfiguration configuration, TokenCredential credential,
        ToolRegistry toolRegistry, IToolExecutor toolExecutor, ILoggerFactory loggerFactory)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var mode = context.Request.Query["mode"].ToString();
        if (!ConversationMode.IsValid(mode))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var connectionString = configuration.GetConnectionString("voice-realtime");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        var logger = loggerFactory.CreateLogger("RealtimeWebSocket");
        using var activity = VoiceTelemetry.Source.StartActivity("voice.realtime.session");
        using var upstream = new ClientWebSocket();
        try
        {
            var connection = new DbConnectionStringBuilder { ConnectionString = connectionString };
            if (!connection.TryGetValue("Endpoint", out var endpoint) ||
                !connection.TryGetValue("Deployment", out var deployment) ||
                !Uri.TryCreate(endpoint?.ToString(), UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseUri.UserInfo) ||
                !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment) ||
                baseUri.AbsolutePath != "/" || string.IsNullOrWhiteSpace(deployment?.ToString()))
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            var uri = new UriBuilder(baseUri)
            {
                Scheme = "wss",
                Path = "/openai/v1/realtime",
                Query = $"model={Uri.EscapeDataString(deployment.ToString()!)}"
            }.Uri;
            var token = await credential.GetTokenAsync(new TokenRequestContext(["https://ai.azure.com/.default"]), context.RequestAborted);
            upstream.Options.SetRequestHeader("Authorization", $"Bearer {token.Token}");
            await upstream.ConnectAsync(uri, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException or AuthenticationFailedException or ArgumentException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Connection failed");
            logger.LogWarning("Could not connect to the realtime service ({ErrorType}).", exception.GetType().Name);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        using var downstream = await context.WebSockets.AcceptWebSocketAsync();
        var started = Stopwatch.GetTimestamp();
        VoiceTelemetry.Sessions.Add(1);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        await using var bridge = new RealtimeBridge(upstream, downstream, toolRegistry, toolExecutor, mode, logger, cancellation.Token);
        var toUpstream = bridge.FromClientAsync();
        var toDownstream = bridge.FromModelAsync();

        try
        {
            await await Task.WhenAny(toUpstream, toDownstream);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (WebSocketException exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "WebSocket disconnected unexpectedly");
            logger.LogWarning("Realtime connection ended unexpectedly ({ErrorType}).", exception.GetType().Name);
        }
        catch (Exception exception) when (exception is InvalidDataException or System.Text.Json.JsonException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Invalid realtime message");
            logger.LogWarning("Realtime message rejected ({ErrorType}).", exception.GetType().Name);
        }
        finally
        {
            await cancellation.CancelAsync();
            upstream.Abort();
            downstream.Abort();
            try { await Task.WhenAll(toUpstream, toDownstream); }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            catch (InvalidDataException) { }
            catch (System.Text.Json.JsonException) { }
            VoiceTelemetry.SessionDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }
}
