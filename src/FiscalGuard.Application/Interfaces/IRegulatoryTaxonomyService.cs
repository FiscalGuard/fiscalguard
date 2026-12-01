namespace FiscalGuard.Application;

public interface IRegulatoryTaxonomyService
{
    Task<RegulatoryTaxonomySummary> GetAsync(CancellationToken cancellationToken);
    IReadOnlyList<RegulatoryTaxonomySignalDto> BuildSignals(string? operationalSegment, string? fiscalProfile);
}
