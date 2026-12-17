namespace AI.Enterprise.Toolbox;

public interface IToolExecutor
{
    Task<ToolResult> ExecuteAsync(string name, string arguments, ToolContext context, CancellationToken cancellationToken);
}
