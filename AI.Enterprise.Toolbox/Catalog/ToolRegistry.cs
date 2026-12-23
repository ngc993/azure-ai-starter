using System.Collections.Frozen;
using System.Text.Json;
using AI.Enterprise.Core;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.Toolbox;

public sealed class ToolRegistry
{
    private readonly IConfiguration configuration;
    private readonly FrozenDictionary<string, ToolDefinition> tools;

    public ToolRegistry(IConfiguration configuration)
    {
        this.configuration = configuration;
        var empty = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");
        var search = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{"query":{"type":"string","minLength":1,"maxLength":2000,"pattern":"\\S"}},"required":["query"],"additionalProperties":false}""");
        tools = new[]
        {
            Define(ToolPolicy.GetUtcTime, "Get the current date and time in UTC.", empty, ToolProvider.Mcp,
                ConversationMode.Work, 15, ToolPolicy.GetUtcTime, "WORK_MCP_URL", true),
            Define(ToolPolicy.GetDailyWellbeingTip, "Get a general daily wellbeing tip.", empty, ToolProvider.Mcp,
                ConversationMode.Personal, 15, ToolPolicy.GetDailyWellbeingTip, "PERSONAL_MCP_URL", true),
            Define(ToolPolicy.SearchWeb, "Search the public web for current information.", search, ToolProvider.Foundry,
                ConversationMode.Personal, 45, "web_search",
                argumentNames: new Dictionary<string, string> { ["query"] = "search_query" }.ToFrozenDictionary())
        }.ToFrozenDictionary(tool => tool.Name, StringComparer.Ordinal);
    }

    public ToolDefinition? Find(string name) => tools.GetValueOrDefault(name);

    public IEnumerable<ToolDefinition> GetAgentMcpTools(string mode) => tools.Values.Where(tool =>
        tool.Provider == ToolProvider.Mcp && !tool.RequiresApproval && IsAllowed(tool, new(mode, "text")));

    public bool IsAgentMcpSelectionValid(string kind, string mode, IReadOnlyCollection<string>? names)
    {
        // Missing selections preserve legacy definitions; an explicit empty list permits no MCP tools.
        if (names is null) return true;
        if (kind == AgentConfigurationRules.RouterKind) return names.Count == 0;
        var available = GetAgentMcpTools(mode).Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        return names.Count <= available.Count && names.Distinct(StringComparer.Ordinal).Count() == names.Count &&
            names.All(name => !string.IsNullOrWhiteSpace(name) && available.Contains(name));
    }

    public IEnumerable<ToolDefinition> GetAvailable(ToolContext context) => tools.Values.Where(tool =>
        IsAllowed(tool, context) && (context.Channel != "voice" || tool.EndpointSetting is null ||
            configuration.GetValue<bool>("Toolbox:UseDevelopmentMcp") ||
            !string.IsNullOrWhiteSpace(configuration[tool.EndpointSetting])));

    public bool IsAllowed(ToolDefinition tool, ToolContext context) =>
        ToolPolicy.IsAllowed(context.Mode, tool.Name) && tool.AllowedModes.Contains(context.Mode) &&
        context.Channel is "text" or "voice" &&
        (tool.Provider != ToolProvider.Mcp || (context.UseMcpTools &&
            (context.AllowedMcpTools is null || context.AllowedMcpTools.Contains(tool.Name)))) &&
        (context.Channel != "voice" || configuration.GetValue($"Voice:Tools:{tool.Name}:Enabled", true));

    private ToolDefinition Define(string name, string description, JsonElement schema, ToolProvider provider,
        string mode, int defaultTimeout, string remoteName, string? endpointSetting = null, bool allowDevelopmentTunnel = false,
        IReadOnlyDictionary<string, string>? argumentNames = null, bool requiresApproval = false)
    {
        var seconds = configuration.GetValue($"Tools:Timeouts:{name}", defaultTimeout);
        if (seconds is < 1 or > 300) throw new InvalidOperationException("Tool timeouts must be between 1 and 300 seconds.");
        return new(name, description, schema, provider, new[] { mode }.ToFrozenSet(StringComparer.Ordinal),
            TimeSpan.FromSeconds(seconds), requiresApproval, remoteName, endpointSetting, allowDevelopmentTunnel, argumentNames);
    }
}
