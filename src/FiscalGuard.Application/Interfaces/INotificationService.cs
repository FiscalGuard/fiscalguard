using FiscalGuard.Domain;

namespace FiscalGuard.Application;

public interface INotificationService
{
    Task CreateForAlertAsync(Alert alert, CancellationToken cancellationToken);
    Task QueueRegulatoryMatchesAsync(
        Guid organizationId,
        Guid radarRunId,
        Guid companyId,
        IReadOnlyList<RegulatoryEmailMatter> matters,
        CancellationToken cancellationToken);
}

public sealed record RegulatoryEmailMatter(
    string Title,
    string Summary,
    string SourceName,
    string SourceUrl,
    string Theme,
    string ImpactLevel,
    int MatchScore,
    string MatchReason,
    string SuggestedAction);
