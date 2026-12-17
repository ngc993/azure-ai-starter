using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AI.Enterprise.Agents.Tools;
using AI.Enterprise.VoiceApi;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace AI.Enterprise.Tests;

public sealed class ToolAdapterTests
{
    [Theory]
    [InlineData("work")]
    [InlineData("personal")]
    public void TextFunctionsUseRegistryMetadataAndSchemas(string mode)
    {
        using var fixture = new ToolExecutionFixture();
        var adapter = new SpecialistTools(fixture.Registry, fixture.Executor, mode, null);
        var functions = adapter.Create(true).Cast<AIFunction>().ToArray();
        var definitions = fixture.Registry.GetAvailable(new(mode, "text")).ToArray();
        Assert.Equal(definitions.Select(tool => tool.Name).Order(), functions.Select(tool => tool.Name).Order());
        foreach (var function in functions)
        {
            var definition = fixture.Registry.Find(function.Name)!;
            Assert.Equal(definition.Description, function.Description);
            Assert.Equal(definition.ArgumentSchema.GetRawText(), function.JsonSchema.GetRawText());
        }
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Fact]
    public async Task TextAdapterExecutesSearchAndRetainsInvocationMetadataWhenMcpIsDisabled()
    {
        using var fixture = new ToolExecutionFixture();
        var notifications = 0;
        var adapter = new SpecialistTools(fixture.Registry, fixture.Executor, "personal",
            () => { notifications++; return Task.CompletedTask; });
        var function = Assert.IsAssignableFrom<AIFunction>(Assert.Single(adapter.Create(false)));
        var output = await function.InvokeAsync(new AIFunctionArguments { ["query"] = "current information" },
            TestContext.Current.CancellationToken);
        Assert.Equal("search_web", function.Name);
        Assert.Contains("citations", Assert.IsType<string>(output));
        Assert.Equal(1, notifications);
        var invocation = Assert.Single(adapter.Invocations);
        Assert.Equal("search_web", invocation.Name);
        Assert.True(invocation.Succeeded);
        Assert.Equal("web_search", Assert.Single(fixture.Http.Requests, request => request.Method == "tools/call").Tool);
    }

    [Theory]
    [InlineData("work", false)]
    [InlineData("personal", false)]
    [InlineData("personal", true)]
    public async Task RealtimeDefinitionsComeFromRegistryAndReplaceClientSuppliedTools(string mode, bool disableSearch)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?>
        {
            ["Voice:Tools:search_web:Enabled"] = disableSearch ? "false" : "true"
        });
        using var upstream = new BufferedWebSocket();
        using var downstream = new BufferedWebSocket("""
            {"type":"session.update","session":{"tools":[{"name":"unauthorized_client_tool"}]}}
            """);
        await using var bridge = new RealtimeBridge(upstream, downstream, fixture.Registry, fixture.Executor,
            mode, NullLogger.Instance, TestContext.Current.CancellationToken);
        await bridge.FromClientAsync();
        using var json = JsonDocument.Parse(Assert.Single(upstream.Sent));
        var session = json.RootElement.GetProperty("session");
        var tools = session.GetProperty("tools").EnumerateArray().ToArray();
        var expected = fixture.Registry.GetAvailable(new(mode, "voice")).ToArray();
        Assert.Equal(expected.Select(tool => tool.Name).Order(), tools.Select(tool => tool.GetProperty("name").GetString()).Order());
        foreach (var tool in tools)
        {
            var definition = fixture.Registry.Find(tool.GetProperty("name").GetString()!)!;
            Assert.Equal(definition.Description, tool.GetProperty("description").GetString());
            Assert.Equal(definition.ArgumentSchema.GetRawText(), tool.GetProperty("parameters").GetRawText());
        }
        Assert.Equal("auto", session.GetProperty("tool_choice").GetString());
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    private sealed class BufferedWebSocket(string? message = null) : WebSocket
    {
        private int received;
        private WebSocketState state = WebSocketState.Open;
        public ConcurrentQueue<string> Sent { get; } = new();
        public override WebSocketCloseStatus? CloseStatus => WebSocketCloseStatus.NormalClosure;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => state;
        public override string? SubProtocol => null;
        public override void Abort() => state = WebSocketState.Aborted;
        public override void Dispose() => state = WebSocketState.Closed;
        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            state = WebSocketState.Closed;
            return Task.CompletedTask;
        }
        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            state = WebSocketState.Closed;
            return Task.CompletedTask;
        }
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (message is not null && Interlocked.Exchange(ref received, 1) == 0)
            {
                var bytes = Encoding.UTF8.GetBytes(message);
                bytes.CopyTo(buffer.AsSpan());
                return Task.FromResult(new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, true));
            }
            state = WebSocketState.CloseReceived;
            return Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true, CloseStatus, null));
        }
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Sent.Enqueue(Encoding.UTF8.GetString(buffer));
            return Task.CompletedTask;
        }
    }
}
