namespace AI.Enterprise.Tests;

public sealed class FoundryToolExecutionTests
{
    [Fact]
    public async Task ManagedDiscoveryIsCachedWithoutSharingTokensOrSessions()
    {
        using var fixture = new ToolExecutionFixture();
        for (var index = 0; index < 2; index++)
            Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"current information"}""", "personal",
                cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(1, fixture.Http.Lists);
        Assert.Equal(2, fixture.Http.Calls);
        Assert.Equal(2, fixture.Credential.Calls);
        Assert.Equal(2, fixture.Http.Initializations);
        Assert.Equal(2, fixture.Http.Deletes);
        Assert.DoesNotContain(fixture.Registry.GetAvailable(new("personal", "text")), tool => tool.Name == "unauthorized_remote_tool");
        var denied = await fixture.ExecuteAsync("unauthorized_remote_tool", mode: "personal",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", denied.Outcome);
        Assert.Equal(2, fixture.Http.Calls);
    }

    [Fact]
    public async Task MetadataExpiresAndIsRefreshed()
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Tools:MetadataCacheSeconds"] = "1" });
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        await Task.Delay(TimeSpan.FromMilliseconds(1100), TestContext.Current.CancellationToken);
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"more news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(2, fixture.Http.Lists);
    }

    [Fact]
    public async Task ChangedEndpointCannotReusePreviousEndpointMetadata()
    {
        using var fixture = new ToolExecutionFixture();
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        fixture.Configuration["PERSONAL_TOOLBOX_URI"] = "https://other-foundry.example.test/tools";
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"more news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(2, fixture.Http.Lists);
        Assert.Contains(fixture.Http.Requests, request => request.Method == "tools/call" && request.Endpoint.Host == "other-foundry.example.test");
    }

    [Theory]
    [InlineData(false, "never", "https://work-tunnel.example.test/")]
    [InlineData(true, "always", "https://work-tunnel.example.test/")]
    [InlineData(true, null, "https://work-tunnel.example.test/")]
    [InlineData(true, "never", "https://stale-tunnel.example.test/")]
    [InlineData(true, "never", null)]
    public async Task OptionalMcpRejectsMissingApprovalOrMismatchedTunnel(bool includePolicy, string? approval, string? server)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Toolbox:UseDevelopmentMcp"] = "true" });
        fixture.Http.IncludePolicy = includePolicy;
        fixture.Http.Approval = approval;
        fixture.Http.ServerUrl = server;
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.Http.Calls);
        Assert.Equal(1, fixture.Http.Deletes);
    }

    [Theory]
    [InlineData("work", "get_utc_time", "https://work-tunnel.example.test/", "work___get_utc_time")]
    [InlineData("personal", "get_daily_wellbeing_tip", "https://personal-tunnel.example.test/", "personal___get_daily_wellbeing_tip")]
    public async Task OptionalMcpUsesCorrectProviderNameAndCurrentEndpoint(string mode, string tool, string server, string remoteName)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Toolbox:UseDevelopmentMcp"] = "true" });
        fixture.Http.ServerUrl = server;
        var result = await fixture.ExecuteAsync(tool, mode: mode, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        var call = Assert.Single(fixture.Http.Requests, request => request.Method == "tools/call");
        Assert.Equal(remoteName, call.Tool);
        Assert.Equal(mode == "work" ? "/work-dev" : "/personal-dev", call.Endpoint.AbsolutePath);
        Assert.NotNull(call.Authorization);
    }

    [Fact]
    public async Task OptionalMcpRevalidatesApprovalForEveryInvocation()
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Toolbox:UseDevelopmentMcp"] = "true" });
        Assert.True((await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        fixture.Http.Approval = "always";
        var result = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(2, fixture.Http.Lists);
        Assert.Equal(1, fixture.Http.Calls);
    }

    [Fact]
    public async Task ManagedSearchRetainsExistingNoPolicyBehaviorButRejectsRequiredApproval()
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Tools:MetadataCacheSeconds"] = "0" });
        fixture.Http.IncludePolicy = false;
        Assert.True((await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken)).Succeeded);
        fixture.Http.IncludePolicy = true;
        fixture.Http.Approval = "always";
        var result = await fixture.ExecuteAsync("search_web", """{"query":"more news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(1, fixture.Http.Calls);
    }

    [Theory]
    [InlineData("http://foundry.example.test/tools")]
    [InlineData("https://user:password@foundry.example.test/tools")]
    [InlineData("https://foundry.example.test/tools#fragment")]
    public async Task InvalidFoundryEndpointCannotReceiveCredentials(string endpoint)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["PERSONAL_TOOLBOX_URI"] = endpoint });
        var result = await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal(0, fixture.Credential.Calls);
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Fact]
    public async Task MissingRegisteredToolDoesNotFallBackToDiscoveredRemoteTools()
    {
        using var fixture = new ToolExecutionFixture();
        fixture.Http.IncludeRequestedTool = false;
        var result = await fixture.ExecuteAsync("search_web", """{"query":"news"}""", "personal",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Equal(1, fixture.Http.Lists);
        Assert.Equal(0, fixture.Http.Calls);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("301")]
    public void InvalidTimeoutConfigurationFailsAtRegistryCreation(string timeout)
    {
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Tools:Timeouts:get_utc_time"] = timeout });
        Assert.Throws<InvalidOperationException>(() => fixture.Registry);
        Assert.Equal(0, fixture.HttpClients.Created);
    }
}
