using AI.Enterprise.Core;

namespace AI.Enterprise.Tests;

public sealed class AgentAccessTests
{
    private static readonly Guid AllowedGroup = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid OtherGroup = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static AgentDefinition Agent => new("support", "Support", "Technical support", "Help the user.", "demo-model",
        "specialist", true, false, false);

    [Fact]
    public void PublicAgentDoesNotRequireGroupMembership() =>
        Assert.True(AgentAccess.IsAllowed(Agent, new HashSet<Guid>()));

    [Fact]
    public void RestrictedAgentAcceptsMembershipInAnyConfiguredGroup()
    {
        var agent = Agent with { Access = AgentAccess.Groups, AllowedGroupIds = [OtherGroup.ToString(), AllowedGroup.ToString()] };
        Assert.True(AgentAccess.IsAllowed(agent, new HashSet<Guid> { AllowedGroup }));
    }

    [Fact]
    public void RestrictedAgentDeniesUnrelatedOrMissingMembership()
    {
        var agent = Agent with { Access = AgentAccess.Groups, AllowedGroupIds = [AllowedGroup.ToString()] };
        Assert.False(AgentAccess.IsAllowed(agent, new HashSet<Guid> { OtherGroup }));
        Assert.False(AgentAccess.IsAllowed(agent, new HashSet<Guid>()));
    }

    [Theory]
    [InlineData("unexpected", null)]
    [InlineData("groups", null)]
    [InlineData("groups", "invalid-group")]
    public void MalformedAccessPoliciesFailClosed(string access, string? group)
    {
        var agent = Agent with { Access = access, AllowedGroupIds = group is null ? null : [group] };
        Assert.False(AgentAccess.IsAllowed(agent, new HashSet<Guid> { AllowedGroup }));
    }

    [Fact]
    public void InvalidEntryDoesNotAllowAnotherValidGroupToBypassValidation()
    {
        var agent = Agent with { Access = AgentAccess.Groups, AllowedGroupIds = [AllowedGroup.ToString(), "invalid"] };
        Assert.False(AgentAccess.IsAllowed(agent, new HashSet<Guid> { AllowedGroup }));
    }

    [Fact]
    public void GroupPolicyRequiresBetweenOneAndOneHundredValidIds()
    {
        Assert.False(AgentAccess.IsValid(AgentAccess.Groups, []));
        Assert.True(AgentAccess.IsValid(AgentAccess.Groups, Enumerable.Repeat(AllowedGroup.ToString(), 100).ToArray()));
        Assert.False(AgentAccess.IsValid(AgentAccess.Groups, Enumerable.Repeat(AllowedGroup.ToString(), 101).ToArray()));
    }

    [Theory]
    [InlineData("work", "work", true, "specialist", true)]
    [InlineData("personal", "personal", true, "specialist", true)]
    [InlineData("work", "personal", true, "specialist", false)]
    [InlineData("personal", "work", true, "specialist", false)]
    [InlineData("work", "work", false, "specialist", false)]
    [InlineData("both", "work", true, "router", false)]
    [InlineData("work", "unknown", true, "specialist", false)]
    public void EligibilitySeparatesModesAndExcludesDisabledAgentsAndRouters(
        string agentMode, string requestedMode, bool enabled, string kind, bool expected)
    {
        var agent = Agent with { Mode = agentMode, Enabled = enabled, Kind = kind };
        Assert.Equal(expected, AgentEligibility.IsEligible(agent, requestedMode, new HashSet<Guid>()));
    }

    [Fact]
    public void OtherwiseEligibleSpecialistStillRequiresAccess()
    {
        var agent = Agent with { Access = AgentAccess.Groups, AllowedGroupIds = [AllowedGroup.ToString()] };
        Assert.False(AgentEligibility.IsEligible(agent, "work", new HashSet<Guid>()));
        Assert.True(AgentEligibility.IsEligible(agent, "work", new HashSet<Guid> { AllowedGroup }));
    }

    [Theory]
    [InlineData("router", "both", true)]
    [InlineData("router", "work", false)]
    [InlineData("specialist", "both", false)]
    [InlineData("specialist", "personal", true)]
    public void RouterAndSpecialistModesHaveDifferentRules(string kind, string mode, bool expected) =>
        Assert.Equal(expected, AgentConfigurationRules.IsModeAllowed(kind, mode));
}
