using FiscalGuard.Domain;

namespace FiscalGuard.Application;

public sealed record CompanyAuditDto(
    Guid CompanyId,
    string LegalName,
    string? TradeName,
    string Cnpj,
    FiscalStatus FiscalStatus,
    string ComplianceStatus,
    int RiskScore,
    string RiskLevel,
    string? RegistrationStatus,
    bool? IsSimplesOption,
    bool? IsMeiOption,
    string? MainCnaeCode,
    string? MainCnaeDescription,
    string? OperationalSegment,
    string? FiscalProfile,
    DateTimeOffset? LastConsultedAt,
    int OpenIssues,
    int CriticalIssues,
    int RegulatorySignals,
    string ComplianceSummary,
    string NextAction,
    IReadOnlyList<AuditRecommendationDto> Recommendations,
    IReadOnlyList<AuditCaseDto> Cases);

public sealed record AuditCaseDto(
    Guid Id,
    string Title,
    string Severity,
    string Status,
    DateTimeOffset DetectedAt,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTimeOffset? DueAt,
    string? Decision,
    string? Notes,
    string? Recommendation);

public sealed record AuditRecommendationDto(
    string Priority,
    string Title,
    string Description,
    string Evidence,
    string SuggestedAction,
    string Source,
    string? SourceUrl);
