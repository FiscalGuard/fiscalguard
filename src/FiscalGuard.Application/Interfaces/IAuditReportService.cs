namespace FiscalGuard.Application;

public interface IAuditReportService
{
    Task<byte[]> GenerateCompanyReportAsync(Guid companyId, CancellationToken cancellationToken);
}
