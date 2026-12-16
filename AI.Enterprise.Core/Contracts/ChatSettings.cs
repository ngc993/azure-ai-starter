namespace AI.Enterprise.Core;

public sealed record ChatSettings(int MaxMessageLength)
{
    public const int MinimumMessageLength = 64;
    public const int MaximumMessageLength = 100_000;
    public static bool IsValid(int value) => value is >= MinimumMessageLength and <= MaximumMessageLength;
}

public sealed record UpdateChatSettingsRequest(int MaxMessageLength);

public interface IChatSettingsRepository
{
    Task<ChatSettings> GetAsync(string environment, CancellationToken cancellationToken);
    Task<ChatSettings> UpdateAsync(string environment, int maxMessageLength, CancellationToken cancellationToken);
}
