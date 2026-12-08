using AI.Enterprise.Core;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapPost("/api/voice", async (ChatRequest request, IConfiguration configuration, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message)) return (IResult)Results.BadRequest("Message is required.");
    var endpoint = configuration["MCP_URL"] ?? throw new InvalidOperationException("MCP_URL is not configured.");
    var transport = new HttpClientTransport(new() { Endpoint = new Uri($"{endpoint.TrimEnd('/')}/mcp") });
    await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    var result = await client.CallToolAsync("ask", new Dictionary<string, object?> { ["message"] = request.Message }, cancellationToken: cancellationToken);
    if (result.IsError is true) throw new InvalidOperationException("The MCP tool call failed.");
    var message = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text
        ?? throw new InvalidOperationException("The MCP response is empty.");
    return Results.Ok(new { message });
});
app.Run();
