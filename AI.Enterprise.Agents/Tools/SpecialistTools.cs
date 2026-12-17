using System.Text.Json;
using System.Collections.Frozen;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using Microsoft.Extensions.AI;

namespace AI.Enterprise.Agents.Tools;

internal sealed class SpecialistTools(ToolRegistry registry, IToolExecutor executor, string mode, Func<Task>? onToolCall)
{
    private readonly List<ToolInvocation> invocations = [];

    public IReadOnlyList<ToolInvocation> Invocations { get { lock (invocations) return invocations.ToArray(); } }

    public IReadOnlyList<AITool> Create(bool useMcpTools, IReadOnlyCollection<string>? allowedMcpTools = null)
    {
        var context = new ToolContext(mode, "text", useMcpTools, allowedMcpTools?.ToFrozenSet(StringComparer.Ordinal));
        return registry.GetAvailable(context).Select(definition => (AITool)new ToolFunction(definition,
            async (arguments, cancellationToken) =>
            {
                if (onToolCall is not null) await onToolCall();
                var succeeded = false;
                try
                {
                    var result = await executor.ExecuteAsync(definition.Name, JsonSerializer.Serialize(arguments), context, cancellationToken);
                    succeeded = result.Succeeded;
                    return result.Output;
                }
                finally { lock (invocations) invocations.Add(new ToolInvocation(definition.Name, succeeded)); }
            })).ToArray();
    }

    private sealed class ToolFunction(ToolDefinition definition, Func<AIFunctionArguments, CancellationToken, Task<string>> invoke) : AIFunction
    {
        public override string Name => definition.Name;
        public override string Description => definition.Description;
        public override JsonElement JsonSchema => definition.ArgumentSchema;
        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) =>
            await invoke(arguments, cancellationToken);
    }
}
