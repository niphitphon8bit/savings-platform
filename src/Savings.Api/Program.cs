using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Savings.Api.Data;
using Savings.Api.Endpoints;
using Savings.Api.Errors;
using Savings.Api.Ledger;

var builder = WebApplication.CreateBuilder(args);

// The connection string is read inside the lambda, when the DbContext is first needed,
// so tests can replace it through configuration.
builder.Services.AddDbContext<SavingsDbContext>((services, options) =>
    options.UseSqlite(services.GetRequiredService<IConfiguration>().GetConnectionString("Savings")));

builder.Services.AddScoped<LedgerService>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(json =>
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();

// Production applies migrations in the release pipeline (a migration bundle), before the new code starts.
// Locally and in tests it is easier to apply them at startup.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<SavingsDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapHealthChecks("/health");
app.MapSavingsEndpoints();

app.Run();
