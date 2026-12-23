using System.Reflection;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace AI.Enterprise.Tests;

public sealed class AgentMcpPersistenceTests
{
    private static readonly AgentDefinition Agent = new("example", "Example", "Help", "Help the user.", "model",
        "specialist", true, false, true, AllowedMcpTools: ["get_utc_time"]);

    [Fact]
    public async Task OmittedOrNullSelectionCannotBroadenExistingPermissions()
    {
        using var fixture = new StoreFixture(Agent with { AllowedMcpTools = [] });
        var request = Request(allowed: null);
        Assert.True(await fixture.Store.UpdateAsync("example", request, TestContext.Current.CancellationToken));
        Assert.Empty(fixture.Repository.Saved!.AllowedMcpTools!);
        Assert.Equal(7, fixture.Repository.ExpectedVersion);
        Assert.Equal(1, fixture.Invalidations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitNonePersistsAndTogglingMcpDoesNotRestoreRemovedFunctions(bool enabled)
    {
        using var fixture = new StoreFixture(Agent);
        Assert.True(await fixture.Store.UpdateAsync("example", Request([]) with { UseMcpTools = enabled },
            TestContext.Current.CancellationToken));
        Assert.Empty(fixture.Repository.Saved!.AllowedMcpTools!);
        Assert.Equal(enabled, fixture.Repository.Saved.UseMcpTools);
        Assert.Equal(1, fixture.Invalidations);
    }

    [Fact]
    public async Task DisablingMcpRetainsItsSavedSelection()
    {
        using var fixture = new StoreFixture(Agent);
        await fixture.Store.UpdateAsync("example", Request(null) with { UseMcpTools = false }, TestContext.Current.CancellationToken);
        Assert.Equal(Agent.AllowedMcpTools, fixture.Repository.Saved!.AllowedMcpTools);
    }

    [Theory]
    [InlineData("get_daily_wellbeing_tip")]
    [InlineData("search_web")]
    [InlineData("unknown")]
    public async Task RejectedSelectionNeverReachesPersistenceOrCacheInvalidation(string name)
    {
        using var fixture = new StoreFixture(Agent);
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Store.UpdateAsync("example", Request([name]),
            TestContext.Current.CancellationToken));
        Assert.Null(fixture.Repository.Saved);
        Assert.Equal(0, fixture.Invalidations);
    }

    [Fact]
    public async Task ModeChangesRequireAnAppropriateSelection()
    {
        using var fixture = new StoreFixture(Agent);
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Store.UpdateAsync("example", Request(null) with { Mode = "personal" },
            TestContext.Current.CancellationToken));
        Assert.True(await fixture.Store.UpdateAsync("example", Request(["get_daily_wellbeing_tip"]) with { Mode = "personal" },
            TestContext.Current.CancellationToken));
        Assert.Equal("personal", fixture.Repository.Saved!.Mode);
        Assert.Equal(["get_daily_wellbeing_tip"], Assert.IsType<string[]>(fixture.Repository.Saved.AllowedMcpTools));
    }

    [Fact]
    public async Task OptimisticConcurrencyFailureDoesNotInvalidateCache()
    {
        using var fixture = new StoreFixture(Agent);
        fixture.Repository.AcceptUpdate = false;
        await Assert.ThrowsAsync<AgentConcurrencyException>(() => fixture.Store.UpdateAsync("example", Request([]),
            TestContext.Current.CancellationToken));
        Assert.Equal(0, fixture.Invalidations);
    }

    [Fact]
    public async Task RouterCannotEnableMcp()
    {
        using var fixture = new StoreFixture(Agent with { Kind = "router", Mode = "both", AllowedMcpTools = null });
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Store.UpdateAsync("example", Request([]),
            TestContext.Current.CancellationToken));
        Assert.Null(fixture.Repository.Saved);
    }

    private static UpdateAgentRequest Request(string[]? allowed) =>
        new("Example", "Updated description", "Help the user.", "model", true, false, true, AllowedMcpTools: allowed);

    private sealed class StoreFixture : IDisposable
    {
        private readonly ToolExecutionFixture tools = new();
        public RecordingRepository Repository { get; }
        public AgentStore Store { get; }
        public int Invalidations { get; private set; }

        public StoreFixture(AgentDefinition definition)
        {
            Repository = new(definition);
            var database = InterfaceStub.Create<IDatabase>((method, _) =>
            {
                if (method.Name != "ScriptEvaluateAsync") throw new InvalidOperationException(method.Name);
                Invalidations++;
                // AgentStore awaits invalidation but does not consume Redis's script return value.
                return Task.FromResult<RedisResult>(null!);
            });
            var redis = InterfaceStub.Create<IConnectionMultiplexer>((method, _) =>
                method.Name == "GetDatabase" ? database : throw new InvalidOperationException(method.Name));
            Store = new(tools.Configuration, redis, Repository, new TestEnvironment(), tools.Registry);
        }

        public void Dispose() => tools.Dispose();
    }

    private sealed class RecordingRepository(AgentDefinition definition) : IAgentRepository
    {
        public AgentDefinition? Saved { get; private set; }
        public long ExpectedVersion { get; private set; }
        public bool AcceptUpdate { get; set; } = true;
        public Task<IReadOnlyList<AgentDefinition>> ListAsync(string environment, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentDefinition>>([definition]);
        public Task<StoredAgent?> GetAsync(string environment, string id, CancellationToken cancellationToken) =>
            Task.FromResult<StoredAgent?>(new(definition, 7));
        public Task<bool> UpdateAsync(string environment, AgentDefinition updated, long expectedVersion, CancellationToken cancellationToken)
        {
            Assert.Equal("Tests", environment);
            Saved = updated;
            ExpectedVersion = expectedVersion;
            return Task.FromResult(AcceptUpdate);
        }
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Tests";
        public string ApplicationName { get; set; } = "AgentMcpPersistenceTests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    public class InterfaceStub : DispatchProxy
    {
        private Func<MethodInfo, object?[]?, object?> handler = null!;
        public static T Create<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
        {
            var value = Create<T, InterfaceStub>();
            ((InterfaceStub)(object)value).handler = handler;
            return value;
        }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => handler(targetMethod!, args);
    }
}
