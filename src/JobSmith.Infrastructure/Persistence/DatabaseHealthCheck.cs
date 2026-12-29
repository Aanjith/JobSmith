using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace JobSmith.Infrastructure.Persistence;

public sealed class DatabaseHealthCheck(JobSmithDbContext context) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext healthCheckContext, CancellationToken cancellationToken = default) =>
        await context.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
}
