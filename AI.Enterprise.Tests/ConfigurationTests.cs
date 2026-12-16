using AI.Enterprise.Core;
using AI.Enterprise.Database.Configuration;

namespace AI.Enterprise.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData(63, false)]
    [InlineData(64, true)]
    [InlineData(4000, true)]
    [InlineData(100000, true)]
    [InlineData(100001, false)]
    public void MessageLengthHonorsBothBoundaries(int value, bool expected) =>
        Assert.Equal(expected, ChatSettings.IsValid(value));

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("personal", null, true)]
    [InlineData(null, "reduced", true)]
    [InlineData("work", "full", true)]
    [InlineData("work", "system", true)]
    [InlineData("both", "system", false)]
    [InlineData("work", "disabled", false)]
    [InlineData("", "system", false)]
    public void PreferencesAllowPartialUpdatesButRejectUnknownValues(string? mode, string? motion, bool expected) =>
        Assert.Equal(expected, new UpdateUserPreferencesRequest(mode, motion).IsValid());

    [Theory]
    [InlineData("Chat:MaxMessageLength", true)]
    [InlineData("chat:maxmessagelength", true)]
    [InlineData("Agents:PersonalAssistant:SystemPrompt", true)]
    [InlineData("Agents:TechnicalSupport:Enabled", true)]
    [InlineData("Foundry:CompactionThreshold", true)]
    [InlineData("ConnectionStrings:agentdb", false)]
    [InlineData("Identity:AdminGroupId", false)]
    [InlineData("Azure:CredentialSource", false)]
    [InlineData("Agents:PersonalAssistant:ApiKey", false)]
    [InlineData("Agents:PersonalAssistant:Nested:SystemPrompt", false)]
    public void DatabaseSettingsCannotOverrideBootstrapIdentityOrCredentials(string key, bool expected) =>
        Assert.Equal(expected, ApplicationSettings.IsApplicationKey(key));

    [Theory]
    [InlineData("work", "get_utc_time", true)]
    [InlineData("personal", "get_daily_wellbeing_tip", true)]
    [InlineData("personal", "search_web", true)]
    [InlineData("work", "search_web", false)]
    [InlineData("personal", "get_utc_time", false)]
    [InlineData(null, "get_utc_time", false)]
    [InlineData("personal", "unknown_tool", false)]
    public void ToolAllowlistIsModeSpecific(string? mode, string tool, bool expected) =>
        Assert.Equal(expected, ToolPolicy.IsAllowed(mode, tool));
}
