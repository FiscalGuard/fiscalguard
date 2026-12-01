namespace FiscalGuard.Application;

public interface IRegulatorySourceHealthService
{
    Task<RegulatorySourceHealthSummary> GetAsync(CancellationToken cancellationToken);
}
