namespace FiscalGuard.Application;

public interface IAuditReportService
{
    Task<byte[]> GenerateCompanyReportAsync(Guid companyId, CancellationToken cancellationToken);
    Task<byte[]> GenerateConsultationReportAsync(Guid companyId, Guid consultationId, CancellationToken cancellationToken);
    Task<byte[]> GenerateRegulatoryRunReportAsync(Guid companyId, Guid runId, CancellationToken cancellationToken);
}
