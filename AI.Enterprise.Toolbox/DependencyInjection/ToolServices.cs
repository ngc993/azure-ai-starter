using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace AI.Enterprise.Toolbox;

public static class ToolServices
{
    public static IServiceCollection AddToolExecution(this IServiceCollection services)
    {
        // JSON-RPC POST requests must never be replayed blindly.
        var client = services.AddHttpClient(McpToolClient.HttpClientName, http => http.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.All
            });
        // This official SDK API is experimental in the installed version. Keep suppression local;
        // removing the global pipeline also avoids its independent timeout overriding tool budgets.
#pragma warning disable EXTEXP0001
        client.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
        services.AddSingleton<ToolRegistry>();
        services.AddSingleton<McpToolClient>();
        services.AddSingleton<FoundryToolProvider>();
        services.AddSingleton<IToolExecutor, ToolExecutor>();
        return services;
    }
}
