using AI.Enterprise.Core;

namespace AI.Enterprise.TextApi;

internal static class RequestIdentity
{
    internal static HashSet<Guid> UserGroups(HttpContext context)
    {
        if (context.User.HasClaim(claim => claim.Type == "_claim_names" || claim.Type == "hasgroups")) return [];
        return context.User.FindAll("groups")
            .Select(claim => Guid.TryParse(claim.Value, out var id) ? (Guid?)id : null)
            .Where(id => id.HasValue).Select(id => id!.Value).ToHashSet();
    }

    internal static ConversationOwner Owner(HttpContext context)
    {
        var tenant = Guid.Parse(context.User.FindFirst("tid")!.Value);
        var user = Guid.Parse(context.User.FindFirst("oid")!.Value);
        return new ConversationOwner(tenant, user);
    }
}
