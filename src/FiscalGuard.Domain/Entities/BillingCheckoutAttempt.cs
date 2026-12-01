namespace FiscalGuard.Domain;

public sealed class BillingCheckoutAttempt : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid PlanId { get; set; }
    public required string ExternalReference { get; set; }
    public string? ProviderCheckoutId { get; set; }
    public string? ProviderCustomerId { get; set; }
    public string? ProviderSubscriptionId { get; set; }
    public string? CheckoutUrl { get; set; }
    public required string Status { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
}
