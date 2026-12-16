using AI.Enterprise.Core;

namespace AI.Enterprise.TextApi;

public sealed class ChatSettingsService(IChatSettingsRepository repository, IConfiguration configuration, IHostEnvironment environment)
{
    private string Scope => configuration["ApplicationConfiguration:Environment"] ?? environment.EnvironmentName;
    public Task<ChatSettings> GetAsync(CancellationToken cancellationToken) => repository.GetAsync(Scope, cancellationToken);
    public Task<ChatSettings> UpdateAsync(int maxMessageLength, CancellationToken cancellationToken) => repository.UpdateAsync(Scope, maxMessageLength, cancellationToken);
}
