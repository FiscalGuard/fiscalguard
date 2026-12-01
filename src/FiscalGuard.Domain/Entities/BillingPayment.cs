namespace FiscalGuard.Domain;

public sealed class BillingPayment : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public required string ProviderPaymentId { get; set; }
    public string? ProviderSubscriptionId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTimeOffset? ProviderCreatedAt { get; set; }
    public required string Status { get; set; }
    public string? BillingType { get; set; }
    public string? InvoiceUrl { get; set; }
    public string? BankSlipUrl { get; set; }
}
