using FiscalGuard.Domain;

namespace FiscalGuard.Application;

public sealed record SubscriptionDto(
    Guid Id,
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? EndsAt,
    int CnpjLimit,
    int UserLimit,
    int MonitoringIntervalMinutes,
    int ActiveCompanies,
    int ActiveUsers,
    int DaysRemaining,
    DateTimeOffset? PastDueSince,
    DateTimeOffset? PastDueGraceEndsAt,
    DateTimeOffset? CancellationRequestedAt,
    bool CanCancel);

public sealed record ChangeSubscriptionPlanRequest(string PlanCode);

public sealed record BillingCheckoutRequest(string PlanCode);

public sealed record BillingCheckoutDto(
    Guid Id,
    string PlanCode,
    string PlanName,
    decimal MonthlyPrice,
    string Status,
    string CheckoutUrl);

public sealed record BillingCheckoutStatusDto(
    Guid Id,
    string PlanCode,
    string PlanName,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt);

public sealed record BillingCancellationDto(Guid SubscriptionId, DateTimeOffset RequestedAt, string Status);

public sealed record BillingPaymentDto(
    string ProviderPaymentId,
    decimal Amount,
    DateOnly? DueDate,
    DateTimeOffset? CreatedAt,
    string Status,
    string? BillingType,
    string? InvoiceUrl,
    string? BankSlipUrl);
