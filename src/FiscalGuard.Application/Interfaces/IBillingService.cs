namespace FiscalGuard.Application;

public interface IBillingService
{
    Task<BillingCheckoutDto> CreateCheckoutAsync(BillingCheckoutRequest request, CancellationToken cancellationToken);
    Task<BillingCheckoutStatusDto> GetCheckoutAsync(Guid checkoutAttemptId, CancellationToken cancellationToken);
    Task<BillingCancellationDto> CancelSubscriptionAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<BillingPaymentDto>> ListPaymentsAsync(CancellationToken cancellationToken);
    Task ProcessAsaasWebhookAsync(string? authenticationToken, System.Text.Json.JsonDocument payload, CancellationToken cancellationToken);
}
