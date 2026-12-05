var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapGet("/api/text", () => Results.Ok(new { message = "Text API raggiungibile" }));
app.Run();
