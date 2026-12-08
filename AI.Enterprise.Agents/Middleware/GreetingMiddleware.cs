using System.Runtime.CompilerServices;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AI.Enterprise.Agents.Middleware;

internal static class GreetingMiddleware
{
    private const string Reply = "Hello! How can I help you?";

    private static readonly HashSet<string> Greetings = new(StringComparer.OrdinalIgnoreCase)
    {
        "hi", "hello", "hey", "good morning", "good afternoon", "good evening",
        "ciao", "salve", "buongiorno", "buonasera"
    };

    public static Task<AgentResponse> RunAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session,
        AgentRunOptions? options,
        AIAgent innerAgent,
        CancellationToken cancellationToken)
    {
        var input = messages.ToList();
        if (IsGreeting(input))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new AgentResponse(new ChatMessage(ChatRole.Assistant, Reply)));
        }

        return innerAgent.RunAsync(input, session, options, cancellationToken);
    }

    public static async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session,
        AgentRunOptions? options,
        AIAgent innerAgent,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var input = messages.ToList();
        if (IsGreeting(input))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new AgentResponseUpdate(ChatRole.Assistant, Reply);
            yield break;
        }

        await foreach (var update in innerAgent.RunStreamingAsync(input, session, options, cancellationToken))
        {
            yield return update;
        }
    }

    private static bool IsGreeting(IReadOnlyList<ChatMessage> messages)
    {
        if (messages.Count != 1 || messages[0].Role != ChatRole.User ||
            messages[0].Contents.Count != 1 || messages[0].Contents[0] is not TextContent text)
        {
            return false;
        }

        return IsGreetingText(text.Text);
    }

    internal static bool IsGreetingText(string text) =>
        Greetings.Contains(text.Trim().TrimEnd('.', '!', '?').TrimEnd());
}
