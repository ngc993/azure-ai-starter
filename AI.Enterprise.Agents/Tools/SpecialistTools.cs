using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using Azure.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.Agents.Tools;

internal sealed class SpecialistTools(IConfiguration configuration, TokenCredential credential, string mode, Func<Task>? onToolCall)
{
    private readonly List<ToolInvocation> invocations = [];

    public IReadOnlyList<ToolInvocation> Invocations { get { lock (invocations) return invocations.ToArray(); } }

    public IReadOnlyList<AITool> Create(bool useMcpTools)
    {
        var tools = new List<AITool>();
        var mcp = new McpTools(configuration, mode);
        if (mode == ConversationMode.Work && useMcpTools)
            tools.Add(AIFunctionFactory.Create((CancellationToken ct) => InvokeAsync(ToolPolicy.GetUtcTime,
                () => ToolboxWebSearch.UseDevelopmentMcp(configuration)
                    ? ToolboxWebSearch.CallDevelopmentMcpAsync(configuration, credential, true, ct)
                    : mcp.GetUtcTimeAsync(ct)), ToolPolicy.GetUtcTime, "Get the current date and time in UTC."));
        if (mode == ConversationMode.Personal)
        {
            if (useMcpTools)
                tools.Add(AIFunctionFactory.Create((CancellationToken ct) => InvokeAsync(ToolPolicy.GetDailyWellbeingTip,
                    () => ToolboxWebSearch.UseDevelopmentMcp(configuration)
                        ? ToolboxWebSearch.CallDevelopmentMcpAsync(configuration, credential, false, ct)
                        : mcp.GetDailyWellbeingTipAsync(ct)), ToolPolicy.GetDailyWellbeingTip, "Get a general daily wellbeing tip."));
            tools.Add(AIFunctionFactory.Create((string query, CancellationToken ct) => InvokeAsync(ToolPolicy.SearchWeb,
                () => ToolboxWebSearch.SearchAsync(configuration, credential, query, ct)), ToolPolicy.SearchWeb, "Search the public web for current information."));
        }
        return tools;
    }

    private async Task<string> InvokeAsync(string name, Func<Task<string>> call)
    {
        if (onToolCall is not null) await onToolCall();
        var succeeded = false;
        try
        {
            var result = await call();
            succeeded = true;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "Error: the tool could not be completed.";
        }
        finally
        {
            lock (invocations) invocations.Add(new ToolInvocation(name, succeeded));
        }
    }
}
