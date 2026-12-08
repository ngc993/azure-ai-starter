namespace AI.Enterprise.Agents;

public sealed class DefaultAgentOptions
{
    public const string SectionName = "Agents:EnterpriseAssistant";

    public string Name { get; set; } = "EnterpriseAssistant";
    public string SystemPrompt { get; set; } = "You are a helpful and concise assistant.";
    public string DeploymentName { get; set; } = "gpt-61-terra";
    public bool UseGreetingMiddleware { get; set; } = true;
    public bool UseMcpTools { get; set; } = true;
}
