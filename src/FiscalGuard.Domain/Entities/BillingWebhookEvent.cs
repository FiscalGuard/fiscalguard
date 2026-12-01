namespace FiscalGuard.Domain;

public sealed class BillingWebhookEvent : Entity
{
    public required string ProviderEventId { get; set; }
    public required string EventType { get; set; }
    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
}
