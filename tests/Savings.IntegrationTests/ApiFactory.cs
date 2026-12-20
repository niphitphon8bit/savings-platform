using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Savings.IntegrationTests;

/// <summary>
/// Starts the real API in memory, with its own SQLite file per test class.
/// Not EF's InMemory provider: that one isn't a relational database, so it would ignore
/// the unique index and the concurrency check that these tests exist to prove.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"savings-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Savings", $"Data Source={_dbPath};Pooling=false");
        builder.UseSetting("Database:MigrateOnStartup", "true");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        File.Delete(_dbPath);
    }
}
