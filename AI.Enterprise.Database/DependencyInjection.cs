using AI.Enterprise.Core;
using AI.Enterprise.Database.Attachments;
using AI.Enterprise.Database.Conversations;
using AI.Enterprise.Database.Agents;
using AI.Enterprise.Database.Configuration;
using AI.Enterprise.Database.Users;
using Microsoft.Extensions.DependencyInjection;

namespace AI.Enterprise.Database;

public static class DependencyInjection
{
    // The host registers the pooled NpgsqlDataSource (for example through Aspire).
    public static IServiceCollection AddEnterpriseDatabase(this IServiceCollection services) => services
        .AddSingleton<IAttachmentRepository, AttachmentRepository>()
        .AddSingleton<IMessageMetadataRepository, MessageMetadataRepository>()
        .AddSingleton<IAgentRepository, AgentRepository>()
        .AddSingleton<IChatSettingsRepository, ChatSettingsRepository>()
        .AddSingleton<IUserPreferencesRepository, UserPreferencesRepository>();
}
