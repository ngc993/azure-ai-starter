using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AI.Enterprise.Toolbox;
using Azure.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AI.Enterprise.Tests;

// Exercises the real MCP SDK over in-memory HTTP. No Azure service or external endpoint is contacted.
internal sealed class ToolExecutionFixture : IDisposable
{
    private readonly ServiceProvider services;
    public ConfigurationManager Configuration { get; }
    public RpcHandler Http { get; } = new();
    public FixtureCredential Credential { get; } = new();
    public FixtureHttpClientFactory HttpClients { get; }
    public ToolRegistry Registry => services.GetRequiredService<ToolRegistry>();
    public IToolExecutor Executor => services.GetRequiredService<IToolExecutor>();

    public ToolExecutionFixture(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        Configuration = new();
        Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WORK_MCP_URL"] = "https://work.example.test",
            ["PERSONAL_MCP_URL"] = "https://personal.example.test/mcp",
            ["PERSONAL_TOOLBOX_URI"] = "https://foundry.example.test/tools",
            ["PERSONAL_TOOLBOX_AUTHORIZATIONSCOPE"] = "https://ai.azure.com/.default",
            ["PERSONAL_TOOLBOX_FOUNDRYFEATURES"] = "toolbox-test",
            ["WORK_TOOLBOX_DEV_URI"] = "https://foundry.example.test/work-dev",
            ["WORK_TOOLBOX_DEV_AUTHORIZATIONSCOPE"] = "https://ai.azure.com/.default",
            ["WORK_TOOLBOX_DEV_FOUNDRYFEATURES"] = "toolbox-test",
            ["PERSONAL_TOOLBOX_DEV_URI"] = "https://foundry.example.test/personal-dev",
            ["PERSONAL_TOOLBOX_DEV_AUTHORIZATIONSCOPE"] = "https://ai.azure.com/.default",
            ["PERSONAL_TOOLBOX_DEV_FOUNDRYFEATURES"] = "toolbox-test",
            ["Toolbox:WorkMcpEndpoint"] = "https://work-tunnel.example.test/",
            ["Toolbox:PersonalMcpEndpoint"] = "https://personal-tunnel.example.test/"
        });
        if (overrides is not null) Configuration.AddInMemoryCollection(overrides);
        HttpClients = new(Http);
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddSingleton<IConfiguration>(Configuration);
        collection.AddSingleton<TokenCredential>(Credential);
        collection.AddToolExecution();
        collection.AddSingleton<IHttpClientFactory>(HttpClients);
        services = collection.BuildServiceProvider();
    }

    public Task<ToolResult> ExecuteAsync(string name = "get_utc_time", string arguments = "{}", string mode = "work",
        string channel = "text", bool useMcpTools = true, CancellationToken cancellationToken = default) =>
        Executor.ExecuteAsync(name, arguments, new(mode, channel, useMcpTools), cancellationToken);

    public void Dispose()
    {
        services.Dispose();
        Http.Dispose();
        Configuration.Dispose();
    }
}

internal sealed class FixtureCredential : TokenCredential
{
    private int calls;
    public int Calls => Volatile.Read(ref calls);
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref calls);
        return new("fixture-access-token", DateTimeOffset.UtcNow.AddMinutes(10));
    }
    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        ValueTask.FromResult(GetToken(requestContext, cancellationToken));
}

internal sealed class FixtureHttpClientFactory(RpcHandler handler) : IHttpClientFactory
{
    private int created;
    private int disposed;
    public int Created => Volatile.Read(ref created);
    public int Disposed => Volatile.Read(ref disposed);
    public HttpClient CreateClient(string name)
    {
        Assert.Equal("tool-execution", name);
        Interlocked.Increment(ref created);
        return new FixtureHttpClient(handler, () => Interlocked.Increment(ref disposed)) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private sealed class FixtureHttpClient(RpcHandler handler, Action onDispose) : HttpClient(handler, disposeHandler: false)
    {
        private int disposed;
        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref disposed, 1) == 0) onDispose();
            base.Dispose(disposing);
        }
    }
}

internal sealed record RpcRequest(string Method, Uri Endpoint, string? Session, string? Authorization, string? Tool, JsonElement? Arguments);

internal sealed class RpcHandler : HttpMessageHandler
{
    private int sessions;
    private int lists;
    private int calls;
    private int deletes;
    public bool UseLegacyHandshake { get; set; } = true;
    public int Initializations => Volatile.Read(ref sessions);
    public int Lists => Volatile.Read(ref lists);
    public int Calls => Volatile.Read(ref calls);
    public int Deletes => Volatile.Read(ref deletes);
    public ConcurrentQueue<RpcRequest> Requests { get; } = new();
    public TaskCompletionSource CallStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool BlockCall { get; set; }
    public HttpStatusCode? CallStatus { get; set; }
    public string? Approval { get; set; } = "never";
    public string? ServerUrl { get; set; } = "https://work-tunnel.example.test/";
    public bool IncludePolicy { get; set; } = true;
    public bool IncludeRequestedTool { get; set; } = true;
    public string Result { get; set; } = """
        {"content":[{"type":"text","text":"first result"},{"type":"text","text":"second result"}],
         "structuredContent":{"answer":"private-result-marker","citations":[{"url":"https://source.example.test/article","title":"Source"}]},
         "_meta":{"citationMarker":"preserved"}}
        """;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var session = request.Headers.TryGetValues("Mcp-Session-Id", out var ids) ? ids.Single() : null;
        var auth = request.Headers.Authorization?.ToString();
        if (request.Method == HttpMethod.Get) return new(HttpStatusCode.MethodNotAllowed);
        if (request.Method == HttpMethod.Delete)
        {
            Interlocked.Increment(ref deletes);
            Requests.Enqueue(new("DELETE", request.RequestUri!, session, auth, null, null));
            return new(HttpStatusCode.OK);
        }
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        var message = JsonNode.Parse(body)!;
        var method = message["method"]!.GetValue<string>();
        var tool = message["params"]?["name"]?.GetValue<string>();
        var arguments = message["params"]?["arguments"] is { } args ? JsonSerializer.SerializeToElement(args) : (JsonElement?)null;
        Requests.Enqueue(new(method, request.RequestUri!, session, auth, tool, arguments));
        if (message["id"] is null) return new(HttpStatusCode.Accepted);

        JsonNode result;
        switch (method)
        {
            case "server/discover":
                if (UseLegacyHandshake)
                    return new(HttpStatusCode.OK)
                    {
                        Content = new StringContent(new JsonObject
                        {
                            ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone(),
                            ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Use initialize." }
                        }.ToJsonString(), Encoding.UTF8, "application/json")
                    };
                result = JsonNode.Parse("""{"supportedVersions":["2026-07-28"],"capabilities":{"tools":{}},"ttlMs":0,"cacheScope":"private"}""")!;
                break;
            case "initialize":
                var id = Interlocked.Increment(ref sessions);
                result = new JsonObject
                {
                    ["protocolVersion"] = message["params"]!["protocolVersion"]!.DeepClone(),
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "in-memory-mcp", ["version"] = "1" }
                };
                var response = Reply(message, result);
                response.Headers.Add("Mcp-Session-Id", $"fixture-session-{id}");
                return response;
            case "tools/list":
                Interlocked.Increment(ref lists);
                var tools = new JsonArray();
                if (IncludeRequestedTool)
                {
                    foreach (var name in new[] { "web_search", "work___get_utc_time", "personal___get_daily_wellbeing_tip" })
                    {
                        var metadata = new JsonObject();
                        if (IncludePolicy)
                            metadata["tool_configuration"] = new JsonObject { ["require_approval"] = Approval, ["server_url"] = ServerUrl };
                        tools.Add(new JsonObject
                        {
                            ["name"] = name, ["description"] = "Fixture tool",
                            ["inputSchema"] = new JsonObject { ["type"] = "object" }, ["_meta"] = metadata
                        });
                    }
                }
                tools.Add(new JsonObject { ["name"] = "unauthorized_remote_tool", ["inputSchema"] = new JsonObject { ["type"] = "object" } });
                result = new JsonObject { ["tools"] = tools };
                break;
            case "tools/call":
                Interlocked.Increment(ref calls);
                CallStarted.TrySetResult();
                if (BlockCall) await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                if (CallStatus is { } status) return new(status) { Content = new StringContent("private-provider-error") };
                result = JsonNode.Parse(Result)!;
                break;
            default:
                throw new InvalidOperationException($"Unexpected fixture RPC method: {method}");
        }
        return Reply(message, result);
    }

    private static HttpResponseMessage Reply(JsonNode request, JsonNode result) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["result"] = result
        }.ToJsonString(), Encoding.UTF8, "application/json")
    };
}
