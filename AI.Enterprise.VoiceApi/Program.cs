using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapGet("/api/voice", async (IConfiguration configuration, CancellationToken cancellationToken) =>
{
    var endpoint = configuration["MCP_URL"] ?? throw new InvalidOperationException("MCP_URL non configurato.");
    var transport = new HttpClientTransport(new() { Endpoint = new Uri($"{endpoint.TrimEnd('/')}/mcp") });
    await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    var result = await client.CallToolAsync("check_flow", new Dictionary<string, object?> { ["source"] = "Voice" }, cancellationToken: cancellationToken);
    if (result.IsError is true) throw new InvalidOperationException("Errore nella chiamata al tool MCP.");
    var message = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text
        ?? throw new InvalidOperationException("Risposta MCP vuota.");
    return Results.Ok(new { message });
});
app.Run();
