namespace FiscalGuard.Application;

public interface IAuditService
{
    Task<CompanyAuditDto?> GetCompanyAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CompanyRegulatoryHistoryDto>> GetRegulatoryHistoryAsync(Guid companyId, CancellationToken cancellationToken);
}
