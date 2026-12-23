using AI.Enterprise.Agents;
using AI.Enterprise.Agents.Persistence;
using AI.Enterprise.Core;
using AI.Enterprise.Toolbox;
using static AI.Enterprise.TextApi.RequestIdentity;

namespace AI.Enterprise.TextApi;

internal static class AgentEndpoints
{
    public static void MapAgentEndpoints(this WebApplication app)
    {
        app.MapGet("/api/agents", async (AgentStore store, CancellationToken cancellationToken) =>
            Results.Ok(await store.ListAsync(cancellationToken))).RequireAuthorization("AgentAdmin");
        app.MapGet("/api/agents/available", async (HttpContext context, string? mode, AgentStore store, CancellationToken cancellationToken) =>
            !ConversationMode.IsValid(mode) ? (IResult)Results.BadRequest("Mode must be work or personal.") : Results.Ok((await store.ListAsync(cancellationToken))
                .Where(agent => AgentEligibility.IsEligible(agent, mode, UserGroups(context)))
                .Select(agent => new { agent.Id, agent.Name, agent.Description, agent.Icon }))).RequireAuthorization("ProfileUser");
        app.MapGet("/api/agents/admin-access", () => Results.NoContent()).RequireAuthorization("AgentAdmin");
        app.MapGet("/api/agents/deployments", (IConfiguration configuration) => Results.Ok(AgentDeployments(configuration))).RequireAuthorization("AgentAdmin");
        app.MapGet("/api/agents/mcp-tools", (ToolRegistry registry) => Results.Ok(
            registry.GetAgentMcpTools(ConversationMode.Work).Concat(registry.GetAgentMcpTools(ConversationMode.Personal))
                .DistinctBy(tool => tool.Name).OrderBy(tool => tool.Name)
                .Select(tool => new
                {
                    tool.Name, tool.Description,
                    Modes = tool.AllowedModes.Where(mode => ToolPolicy.IsAllowed(mode, tool.Name)).Order().ToArray()
                }))).RequireAuthorization("AgentAdmin");
        app.MapPut("/api/agents/{id}", async (string id, UpdateAgentRequest request, AgentStore store, IConfiguration configuration, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Description) || string.IsNullOrWhiteSpace(request.SystemPrompt) ||
                string.IsNullOrWhiteSpace(request.DeploymentName))
            {
                return (IResult)Results.BadRequest("Name, description, system prompt, and deployment name are required.");
            }

            var deployments = AgentDeployments(configuration);
            if (deployments.Length == 0)
                return Results.Problem("No agent model deployments are configured by the host.", statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!deployments.Contains(request.DeploymentName, StringComparer.Ordinal))
                return Results.BadRequest("The selected model deployment is not available for agents.");
            if (request.Icon is not null && !AgentIcons.IsValid(request.Icon))
                return Results.BadRequest("The selected agent icon is not supported.");
            var existingAgent = await store.GetAsync(id, cancellationToken);
            if (existingAgent is null) return Results.NotFound();
            if (request.Mode is not null && !AgentConfigurationRules.IsModeAllowed(existingAgent.Kind, request.Mode))
                return Results.BadRequest("Specialists must belong to work or personal; the router is shared by both modes.");
            if (!AgentAccess.IsValid(request.Access ?? existingAgent.Access, request.AllowedGroupIds ?? existingAgent.AllowedGroupIds))
                return Results.BadRequest("Select all users or provide up to 100 valid Microsoft Entra group object IDs.");

            try { return await store.UpdateAsync(id, request, cancellationToken) ? (IResult)Results.NoContent() : Results.NotFound(); }
            catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
            catch (AgentConcurrencyException ex) { return Results.Conflict(ex.Message); }
        }).RequireAuthorization("AgentAdmin");
    }

    private static string[] AgentDeployments(IConfiguration configuration) => configuration.GetSection("AgentDeployments").GetChildren()
        .Select(section => section.Value)
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Select(name => name!)
        .Distinct(StringComparer.Ordinal)
        .ToArray();
}
