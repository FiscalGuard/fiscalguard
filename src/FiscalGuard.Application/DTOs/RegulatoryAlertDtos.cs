namespace FiscalGuard.Application;

public sealed record RegulatoryAlertDto(
    string Id,
    string Title,
    string Summary,
    string Source,
    string SourceUrl,
    string SourceType,
    string Theme,
    string ImpactLevel,
    string ImpactReason,
    string BusinessImpact,
    string SuggestedAction,
    DateTimeOffset? PresentedAt,
    int AffectedCompaniesCount,
    IReadOnlyList<RegulatoryAffectedCompanyDto> AffectedCompanies);

public sealed record RegulatoryAffectedCompanyDto(
    Guid Id,
    string LegalName,
    string Cnpj,
    string Reason,
    int Score,
    string MatchedTerms);

public sealed record RegulatorySourceDiagnosticDto(
    string SourceKey,
    string SourceName,
    bool Success,
    int DocumentsFound,
    int DocumentsAccepted,
    long DurationMs,
    string? Error,
    string? StatusMessage,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt);

public sealed record RegulatoryRadarSummary(
    DateTimeOffset GeneratedAt,
    string Source,
    bool FromCache,
    DateTimeOffset? CachedUntil,
    IReadOnlyList<string> MonitoredThemes,
    IReadOnlyList<RegulatorySourceDiagnosticDto> Diagnostics,
    int DocumentsStored,
    int MatchesStored,
    string MatchingModel,
    IReadOnlyList<RegulatoryAlertDto> Alerts,
    bool HasSnapshot = true);

public sealed record RegulatoryTaxonomySummary(
    DateTimeOffset GeneratedAt,
    string Version,
    IReadOnlyList<RegulatoryTaxonomySegmentDto> Segments,
    IReadOnlyList<string> ProfileHints);

public sealed record RegulatoryTaxonomySegmentDto(
    string Key,
    string Name,
    string Description,
    IReadOnlyList<string> ProfileTerms,
    IReadOnlyList<string> RegulatoryTerms,
    string BusinessValue,
    string SuggestedUse);

public sealed record RegulatoryTaxonomySignalDto(
    string Label,
    IReadOnlyList<string> Terms,
    int Score,
    string Reason);

public sealed record RegulatorySourceHealthSummary(
    DateTimeOffset GeneratedAt,
    int TotalSources,
    int OnlineSources,
    int AttentionSources,
    int OfflineSources,
    DateTimeOffset? LastSuccessfulRunAt,
    IReadOnlyList<RegulatorySourceHealthDto> Sources);

public sealed record RegulatorySourceHealthDto(
    string SourceKey,
    string SourceName,
    string Status,
    string StatusLabel,
    DateTimeOffset? LastRunAt,
    DateTimeOffset? LastSuccessAt,
    int DocumentsFoundLastRun,
    int DocumentsAcceptedLastRun,
    int TotalRuns,
    int TotalDocumentsAccepted,
    decimal SuccessRatePercent,
    long AverageDurationMs,
    string? LastError,
    string? StatusMessage);

