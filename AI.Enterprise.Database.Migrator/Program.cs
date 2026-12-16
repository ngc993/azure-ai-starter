using AI.Enterprise.Database.Migrations;
using AI.Enterprise.Database.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("agentdb");
using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Database.Migrator");
try
{
    await DatabaseMigrator.MigrateAsync(host.Services.GetRequiredService<NpgsqlDataSource>());
    var demoDefaults = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory).AddJsonFile("database.defaults.json").Build();
    var values = demoDefaults.AsEnumerable().Where(item => item.Value is not null && ApplicationSettings.IsApplicationKey(item.Key))
        .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
    foreach (var setting in builder.Configuration.GetSection("DatabaseSeed:Values").AsEnumerable(makePathsRelative: true))
        if (setting.Value is not null && ApplicationSettings.IsApplicationKey(setting.Key)) values[setting.Key] = setting.Value;
    await DatabaseDefaults.SeedAsync(host.Services.GetRequiredService<NpgsqlDataSource>(),
        new ConfigurationBuilder().AddInMemoryCollection(values).Build(),
        builder.Configuration["ApplicationConfiguration:Environment"] ?? builder.Environment.EnvironmentName);
    logger.LogInformation("Database migrations and create-only configuration initialization completed successfully.");
    return 0;
}
catch (Exception exception)
{
    logger.LogError(exception, "Database migrations failed. Dependent services must not start.");
    return 1;
}
