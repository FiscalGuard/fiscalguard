using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FiscalGuard.Api.Health;

public sealed class DatabaseHealthCheck(FiscalGuard.Infrastructure.FiscalGuardDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Banco de dados acessível.")
                : HealthCheckResult.Unhealthy("Banco de dados indisponível.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Falha ao verificar o banco de dados.", exception);
        }
    }
}
