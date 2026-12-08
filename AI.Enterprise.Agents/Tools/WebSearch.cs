using System.ComponentModel;
using Microsoft.Extensions.Configuration;

namespace AI.Enterprise.Agents.Tools;

internal sealed class WebSearch(IConfiguration configuration)
{
    [Description("Search the public internet for current information.")]
    public async Task<string> SearchAsync([Description("Search query")] string query, CancellationToken cancellationToken)
    {
        var endpoint = configuration["PERSONAL_SEARCH_URL"] ?? throw new InvalidOperationException("Personal search is not configured.");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Invalid personal search endpoint.");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var separator = string.IsNullOrEmpty(uri.Query) ? "?" : "&";
        return await client.GetStringAsync(endpoint + separator + "q=" + Uri.EscapeDataString(query), cancellationToken);
    }
}
