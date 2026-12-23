using System.Text.Json;
using AI.Enterprise.Agents.Tools;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using Microsoft.Extensions.AI;

namespace AI.Enterprise.Tests;

public sealed class AgentMcpSelectionTests
{
    [Theory]
    [InlineData("work", "get_utc_time", true)]
    [InlineData("personal", "get_daily_wellbeing_tip", true)]
    [InlineData("work", "get_daily_wellbeing_tip", false)]
    [InlineData("personal", "get_utc_time", false)]
    [InlineData("personal", "search_web", false)]
    [InlineData("work", "unknown_tool", false)]
    [InlineData("work", "", false)]
    public void SavedSelectionsContainOnlySupportedMcpFunctionsForTheirMode(string mode, string name, bool expected)
    {
        using var fixture = new ToolExecutionFixture();
        Assert.Equal(expected, fixture.Registry.IsAgentMcpSelectionValid("specialist", mode, [name]));
    }

    [Fact]
    public void CatalogUsesOnlyModeAppropriateMcpToolsWithoutOpeningConnections()
    {
        using var fixture = new ToolExecutionFixture();
        Assert.Equal("get_utc_time", Assert.Single(fixture.Registry.GetAgentMcpTools("work")).Name);
        Assert.Equal("get_daily_wellbeing_tip", Assert.Single(fixture.Registry.GetAgentMcpTools("personal")).Name);
        Assert.Empty(fixture.Registry.GetAgentMcpTools("both"));
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Fact]
    public void ValidationPreservesLegacyNullAndExplicitNoneButRejectsDuplicatesAndRouterTools()
    {
        using var fixture = new ToolExecutionFixture();
        Assert.True(fixture.Registry.IsAgentMcpSelectionValid("specialist", "work", null));
        Assert.True(fixture.Registry.IsAgentMcpSelectionValid("specialist", "work", []));
        Assert.True(fixture.Registry.IsAgentMcpSelectionValid("router", "both", []));
        Assert.False(fixture.Registry.IsAgentMcpSelectionValid("router", "both", ["get_utc_time"]));
        Assert.False(fixture.Registry.IsAgentMcpSelectionValid("specialist", "work", ["get_utc_time", "get_utc_time"]));
        Assert.False(fixture.Registry.IsAgentMcpSelectionValid("specialist", "work", [null!]));
    }

    [Fact]
    public async Task UnselectedToolsAreDeniedDuringExecutionBeforeProviderIo()
    {
        using var fixture = new ToolExecutionFixture();
        var context = new ToolContext("work", "text", true, new HashSet<string>());
        Assert.Empty(fixture.Registry.GetAvailable(context));
        var result = await fixture.Executor.ExecuteAsync("get_utc_time", "{}", context, TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
        Assert.Equal(0, fixture.Credential.Calls);
    }

    [Fact]
    public async Task ASelectedPersonalNameCannotBypassWorkIsolation()
    {
        using var fixture = new ToolExecutionFixture();
        var context = new ToolContext("work", "text", true, new HashSet<string> { "get_daily_wellbeing_tip" });
        var result = await fixture.Executor.ExecuteAsync("get_daily_wellbeing_tip", "{}", context, TestContext.Current.CancellationToken);
        Assert.Equal("authorization_failure", result.Outcome);
        Assert.Equal(0, fixture.HttpClients.Created);
    }

    [Fact]
    public async Task TextAdapterTakesAnImmutableSnapshotOfPermissions()
    {
        using var fixture = new ToolExecutionFixture();
        var names = new HashSet<string> { "get_utc_time" };
        var adapter = new SpecialistTools(fixture.Registry, fixture.Executor, "work", null);
        var function = Assert.IsAssignableFrom<AIFunction>(Assert.Single(adapter.Create(true, names)));
        names.Clear();
        await function.InvokeAsync(new AIFunctionArguments(), TestContext.Current.CancellationToken);
        Assert.True(Assert.Single(adapter.Invocations).Succeeded);
        Assert.Equal(1, fixture.Http.Calls);
    }

    [Fact]
    public void ExplicitNoneDoesNotDisableManagedSearchOrIndependentVoiceTools()
    {
        using var fixture = new ToolExecutionFixture();
        var work = new SpecialistTools(fixture.Registry, fixture.Executor, "work", null);
        var personal = new SpecialistTools(fixture.Registry, fixture.Executor, "personal", null);
        Assert.Empty(work.Create(true, []));
        Assert.Equal("search_web", Assert.Single(personal.Create(true, [])).Name);
        Assert.Equal("get_utc_time", Assert.Single(fixture.Registry.GetAvailable(new("work", "voice"))).Name);
        Assert.Empty(work.Create(false, ["get_utc_time"]));
    }

    [Fact]
    public void LegacyJsonAndExplicitSelectionsRoundTripWithoutLosingTheirDifferentMeanings()
    {
        const string legacy = """
            {"Id":"example","Name":"Example","Description":"Help","SystemPrompt":"Help the user.",
            "DeploymentName":"model","Kind":"specialist","Enabled":true,"UseGreetingMiddleware":false,"UseMcpTools":true}
            """;
        var agent = JsonSerializer.Deserialize<AgentDefinition>(legacy)!;
        Assert.Null(agent.AllowedMcpTools);
        foreach (var names in new[] { Array.Empty<string>(), new[] { "get_utc_time" } })
        {
            var restored = JsonSerializer.Deserialize<AgentDefinition>(JsonSerializer.Serialize(agent with { AllowedMcpTools = names }))!;
            Assert.NotNull(restored.AllowedMcpTools);
            Assert.Equal(names, restored.AllowedMcpTools);
        }
    }
}
