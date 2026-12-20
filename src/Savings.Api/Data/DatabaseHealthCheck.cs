using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Savings.Api.Data;

/// <summary>/health reports Unhealthy when the database can't be reached, so a load balancer stops sending traffic.</summary>
public sealed class DatabaseHealthCheck(SavingsDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Cannot connect to the database.");
}
