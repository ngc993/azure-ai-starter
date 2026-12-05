var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapGet("/api/voice", () => Results.Ok(new { message = "Voice API raggiungibile" }));
app.Run();
