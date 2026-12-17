using System.Net;
using System.Text.Json;
using AI.Enterprise.Toolbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AI.Enterprise.Tests;

public sealed class ToolExecutionTests
{
    [Theory]
    [InlineData("work", "text", "get_utc_time")]
    [InlineData("personal", "text", "get_daily_wellbeing_tip,search_web")]
    [InlineData("work", "voice", "get_utc_time")]
    [InlineData("personal", "voice", "get_daily_wellbeing_tip,search_web")]
    public void RegistrySeparatesModesAndDoesNotInitializeClients(string mode, string channel, string expected)
    {
        using var fixture = new ToolExecutionFixture();
        var actual = fixture.Registry.GetAvailable(new(mode, channel)).Select(tool => tool.Name).Order();
        Assert.Equal(expected.Split(',').Order(), actual);
        Assert.Equal(0, fixture.HttpClients.Created);
        Assert.Equal(0, fixture.Credential.Calls);
    }

    [Fact]
    public async Task DisabledAgentMcpStillAllowsPersonalSearch()
    {
        using var fixture = new ToolExecutionFixture();
        var tools = fixture.Registry.GetAvailable(new("personal", "text", false));
        Assert.Equal("search_web", Assert.Single(tools).Name);
        var result = await fixture.ExecuteAsync("get_daily_wellbeing_tip", mode: "personal", useMcpTools: false,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"current information"}""", "personal",
            useMcpTools: false, cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
    }

    [Fact]
    public async Task VoiceFlagsAffectBothRegistrationAndExecutionWithoutChangingText()
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Voice:Tools:search_web:Enabled"] = "false" });
        Assert.DoesNotContain(fixture.Registry.GetAvailable(new("personal", "voice")), tool => tool.Name == "search_web");
        Assert.Contains(fixture.Registry.GetAvailable(new("personal", "text")), tool => tool.Name == "search_web");
        var result = await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal", "voice",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Theory]
    [InlineData("personal", "text", "get_utc_time")]
    [InlineData("work", "voice", "get_daily_wellbeing_tip")]
    [InlineData("work", "text", "search_web")]
    [InlineData("both", "text", "get_utc_time")]
    [InlineData("work", "untrusted", "get_utc_time")]
    [InlineData("personal", "voice", "unauthorized_remote_tool")]
    public async Task ExecutionEnforcesAuthorizationBeforeAnyIo(string mode, string channel, string tool)
    {
        using var fixture = new ToolExecutionFixture();
        var result = await fixture.ExecuteAsync(tool, mode: mode, channel: channel, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
        Assert.Equal(0, fixture.Credential.Calls);
    }

    [Theory]
    [InlineData("get_utc_time", "work", "[]")]
    [InlineData("get_utc_time", "work", "null")]
    [InlineData("get_utc_time", "work", "{")]
    [InlineData("get_utc_time", "work", """{"unexpected":true}""")]
    [InlineData("search_web", "personal", "{}")]
    [InlineData("search_web", "personal", """{"query":7}""")]
    [InlineData("search_web", "personal", """{"query":""}""")]
    [InlineData("search_web", "personal", """{"query":"   "}""")]
    [InlineData("search_web", "personal", """{"query":"news","extra":"data"}""")]
    [InlineData("search_web", "personal", """{"query":"first","query":"second"}""")]
    public async Task InvalidArgumentsNeverReachProviders(string tool, string mode, string arguments)
    {
        using var fixture = new ToolExecutionFixture();
        var result = await fixture.ExecuteAsync(tool, arguments, mode, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("invalid_arguments", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Theory]
    [InlineData(2000, true)]
    [InlineData(2001, false)]
    public async Task SearchQueryLengthHasAProviderIndependentBoundary(int length, bool expected)
    {
        using var fixture = new ToolExecutionFixture();
        var result = await fixture.ExecuteAsync("search_web", JsonSerializer.Serialize(new { query = new string('a', length) }),
            "personal", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.Succeeded);
        Assert.Equal(expected ? 1 : 0, fixture.Http.Calls);
    }

    [Theory]
    [InlineData("https://work.example.test", "get_utc_time", "work")]
    [InlineData("https://work.example.test/mcp", "get_utc_time", "work")]
    [InlineData("https://work.example.test/mcp/", "get_utc_time", "work")]
    [InlineData("http://personal.example.test", "get_daily_wellbeing_tip", "personal")]
    public async Task DirectMcpUsesCanonicalEndpointWithoutDiscoveryOrAzureCredentials(string endpoint, string tool, string mode)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?>
        {
            [mode == "work" ? "WORK_MCP_URL" : "PERSONAL_MCP_URL"] = endpoint
        });
        var result = await fixture.ExecuteAsync(tool, mode: mode, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        var call = Assert.Single(fixture.Http.Requests, request => request.Method == "tools/call");
        Assert.Equal("/mcp", call.Endpoint.AbsolutePath);
        Assert.Equal(tool, call.Tool);
        Assert.Null(call.Authorization);
        Assert.Equal(0, fixture.Http.Lists);
        Assert.Equal(0, fixture.Credential.Calls);
        Assert.Equal(1, fixture.Http.Deletes);
        Assert.Equal(fixture.HttpClients.Created, fixture.HttpClients.Disposed);
    }

    [Theory]
    [InlineData("file:///private/mcp")]
    [InlineData("https://user:password@work.example.test")]
    [InlineData("https://work.example.test/mcp?token=private")]
    [InlineData("https://work.example.test/mcp#fragment")]
    public async Task InvalidDirectEndpointFailsBeforeHttp(string endpoint)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["WORK_MCP_URL"] = endpoint });
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal(0, fixture.HttpClients.Created);
        Assert.DoesNotContain("private", result.Output);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("voice")]
    public async Task NormalizedResultsKeepEveryContentBlockStructuredDataAndCitations(string channel)
    {
        using var fixture = new ToolExecutionFixture();
        var result = await fixture.ExecuteAsync("search_web", """{"query":"current information"}""", "personal", channel,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        using var json = JsonDocument.Parse(result.Output);
        Assert.Equal(2, json.RootElement.GetProperty("content").GetArrayLength());
        Assert.Equal("second result", json.RootElement.GetProperty("content")[1].GetProperty("text").GetString());
        Assert.Equal("https://source.example.test/article",
            json.RootElement.GetProperty("structuredContent").GetProperty("citations")[0].GetProperty("url").GetString());
        Assert.Equal("preserved", json.RootElement.GetProperty("_meta").GetProperty("citationMarker").GetString());
        var call = Assert.Single(fixture.Http.Requests, request => request.Method == "tools/call");
        Assert.Equal("web_search", call.Tool);
        Assert.Equal("current information", call.Arguments!.Value.GetProperty("search_query").GetString());
        Assert.False(call.Arguments.Value.TryGetProperty("query", out _));
        Assert.Equal("Bearer fixture-access-token", call.Authorization);
    }

    [Fact]
    public async Task LatestStatelessProtocolDoesNotCreateOrLeakLegacySessions()
    {
        using var fixture = new ToolExecutionFixture();
        fixture.Http.UseLegacyHandshake = false;
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        Assert.Equal(0, fixture.Http.Initializations);
        Assert.Equal(0, fixture.Http.Deletes);
        Assert.Null(Assert.Single(fixture.Http.Requests, request => request.Method == "tools/call").Session);
        Assert.Equal(1, fixture.HttpClients.Disposed);
    }

    [Fact]
    public async Task ConcurrentCallsNeverShareMcpSessionsAndAlwaysDisposeClients()
    {
        using var fixture = new ToolExecutionFixture();
        var results = await Task.WhenAll(
            fixture.ExecuteAsync(channel: "text", cancellationToken: TestContext.Current.CancellationToken),
            fixture.ExecuteAsync(channel: "voice", cancellationToken: TestContext.Current.CancellationToken));
        Assert.All(results, result => Assert.True(result.Succeeded));
        var sessions = fixture.Http.Requests.Where(request => request.Method == "tools/call").Select(request => request.Session).ToArray();
        Assert.Equal(2, sessions.Distinct().Count());
        Assert.DoesNotContain(sessions, session => session is null);
        Assert.Equal(2, fixture.Http.Initializations);
        Assert.Equal(2, fixture.Http.Deletes);
        Assert.Equal(2, fixture.HttpClients.Disposed);
    }

    [Fact]
    public async Task TimeoutReturnsSafeResultAndDisposesSession()
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Tools:Timeouts:get_utc_time"] = "1" });
        fixture.Http.BlockCall = true;
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("timeout", result.Outcome);
        Assert.Equal(1, fixture.Http.Calls);
        Assert.Equal(1, fixture.Http.Deletes);
        Assert.Equal(1, fixture.HttpClients.Disposed);
    }

    [Fact]
    public async Task CallerCancellationPropagatesAndDisposesSession()
    {
        using var fixture = new ToolExecutionFixture();
        fixture.Http.BlockCall = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var execution = fixture.ExecuteAsync(cancellationToken: cancellation.Token);
        await fixture.Http.CallStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        Assert.Equal(1, fixture.Http.Deletes);
        Assert.Equal(1, fixture.HttpClients.Disposed);
    }

    [Fact]
    public async Task ProviderErrorsAreRedacted()
    {
        using var fixture = new ToolExecutionFixture();
        fixture.Http.Result = """{"isError":true,"content":[{"type":"text","text":"private-provider-error"}]}""";
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("provider_error", result.Outcome);
        Assert.Equal("The requested tool is unavailable.", result.Output);
    }

    [Fact]
    public async Task ServiceDefaultsNeverRetriesMcpPostOnTransientFailure()
    {
        using var handler = new RpcHandler { CallStatus = HttpStatusCode.ServiceUnavailable };
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing", Args = [] });
        builder.Configuration["WORK_MCP_URL"] = "https://work.example.test";
        builder.AddServiceDefaults();
        builder.Services.AddSingleton<Azure.Core.TokenCredential>(new FixtureCredential());
        builder.Services.AddToolExecution();
        builder.Services.AddHttpClient("tool-execution").ConfigurePrimaryHttpMessageHandler(() => handler);
        using var host = builder.Build();
        var executor = host.Services.GetRequiredService<IToolExecutor>();
        var result = await executor.ExecuteAsync("get_utc_time", "{}", new("work", "text"), TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal(1, handler.Calls);
        Assert.DoesNotContain("private-provider-error", result.Output);
    }
}
