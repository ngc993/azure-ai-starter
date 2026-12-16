namespace AI.Enterprise.AppHost.Resources;

internal static class ResourceSkus
{
    public static string Read(IDistributedApplicationBuilder builder, string resource, string fallback)
    {
        var value = builder.Configuration[$"Azure:Resources:{resource}:Sku"] ?? fallback;
        return !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : throw new InvalidOperationException($"Azure:Resources:{resource}:Sku must not be empty.");
    }
}
