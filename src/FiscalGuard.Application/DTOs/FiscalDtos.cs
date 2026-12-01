using FiscalGuard.Domain;

namespace FiscalGuard.Application;

public sealed record FiscalIssueDto(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    IssueType Type,
    string Title,
    string Description,
    IssueSeverity Severity,
    IssueStatus Status,
    DateTimeOffset DetectedAt,
    string? Recommendation,
    string EvidenceType,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTimeOffset? DueAt,
    string? Decision,
    string? Notes);

public sealed record FiscalIssueDetailsDto(
    Guid Id,
    Guid CompanyId,
    string CompanyName,
    IssueType Type,
    string Title,
    string Description,
    IssueSeverity Severity,
    IssueStatus Status,
    IssueOrigin Origin,
    string? ExternalIdentifier,
    DateTimeOffset DetectedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ResolvedAt,
    string? Notes,
    string? Recommendation,
    string EvidenceType,
    string DeduplicationKey,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTimeOffset? DueAt,
    string? Decision,
    IReadOnlyList<FiscalIssueHistoryDto> History);

public sealed record FiscalIssueHistoryDto(
    Guid Id,
    string Action,
    IssueStatus PreviousStatus,
    IssueStatus NewStatus,
    Guid? PreviousAssigneeUserId,
    Guid? NewAssigneeUserId,
    string? PreviousAssigneeName,
    string? NewAssigneeName,
    DateTimeOffset? PreviousDueAt,
    DateTimeOffset? NewDueAt,
    string? PreviousDecision,
    string? NewDecision,
    string? Notes,
    string? ActorName,
    DateTimeOffset CreatedAt);

public sealed record UpdateIssueStatusRequest(
    IssueStatus Status,
    string? Notes);

public sealed record UpdateIssueCaseRequest(
    IssueStatus Status,
    Guid? AssignedToUserId,
    DateTimeOffset? DueAt,
    string? Decision,
    string? Notes);

public sealed record FiscalConsultationResult(
    string Provider,
    FiscalStatus Status,
    bool Success,
    string RawPayloadProtected,
    string? Error,
    IReadOnlyList<FiscalFinding> Findings,
    FiscalCompanySnapshot? CompanySnapshot = null);

public sealed record FiscalFinding(
    string ExternalKey,
    IssueType Type,
    string Title,
    string Description,
    IssueSeverity Severity,
    string? Recommendation = null,
    string EvidenceType = "Dado derivado");

public sealed record FiscalCompanySnapshot(
    string? LegalName,
    string? TradeName,
    string? RegistrationStatus,
    DateOnly? RegistrationStatusDate,
    string? MainCnaeCode,
    string? MainCnaeDescription,
    string? PublicAddress,
    string? PublicDataSource,
    DateTimeOffset PublicDataUpdatedAt,
    bool? IsSimplesOption,
    bool? IsMeiOption);
