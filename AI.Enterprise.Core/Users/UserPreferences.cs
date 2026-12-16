namespace AI.Enterprise.Core;

public sealed record UserPreferences(string DefaultMode = ConversationMode.Work, string Motion = "system");
public sealed record UpdateUserPreferencesRequest(string? DefaultMode = null, string? Motion = null)
{
    public bool IsValid() => (DefaultMode is not null || Motion is not null)
        && (DefaultMode is null or ConversationMode.Work or ConversationMode.Personal)
        && (Motion is null or "system" or "full" or "reduced");
}

public interface IUserPreferencesRepository
{
    Task<UserPreferences> GetAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
    Task<UserPreferences> UpdateAsync(Guid tenantId, Guid userId, UpdateUserPreferencesRequest request, CancellationToken cancellationToken);
}
