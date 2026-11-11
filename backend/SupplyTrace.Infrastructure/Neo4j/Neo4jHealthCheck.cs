using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Neo4j.Driver;

namespace SupplyTrace.Infrastructure.Neo4j;

public sealed class Neo4jHealthCheck(IDriver driver, IOptions<Neo4jOptions> options)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var session = driver.AsyncSession(config => config
                .WithDatabase(options.Value.Database)
                .WithDefaultAccessMode(AccessMode.Read));
            await session.ExecuteReadAsync(async transaction =>
            {
                var cursor = await transaction.RunAsync("RETURN 1 AS value");
                await cursor.ConsumeAsync();
            });
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Neo4j connection failed.", exception);
        }
    }
}
