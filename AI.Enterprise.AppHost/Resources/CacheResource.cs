using Aspire.Hosting.ApplicationModel;

namespace AI.Enterprise.AppHost.Resources;

internal static class CacheResource
{
    public static IResourceBuilder<RedisResource> Add(IDistributedApplicationBuilder builder) => builder.AddRedis("agentcache");
}
