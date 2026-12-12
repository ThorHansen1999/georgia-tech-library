using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BuildingBlocks.Messaging;

public sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var conn = await connection.GetAsync(ct);
            return conn.IsOpen
                ? HealthCheckResult.Healthy("Connected to RabbitMQ")
                : HealthCheckResult.Unhealthy("RabbitMQ connection is closed (recovering)");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Cannot connect to RabbitMQ", ex);
        }
    }
}
