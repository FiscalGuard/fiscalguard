namespace FiscalGuard.Domain;

public sealed class FiscalIssueHistory : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid FiscalIssueId { get; set; }
    public IssueStatus PreviousStatus { get; set; }
    public IssueStatus NewStatus { get; set; }
    public string Action { get; set; } = "status_changed";
    public Guid? ActorUserId { get; set; }
    public Guid? PreviousAssigneeUserId { get; set; }
    public Guid? NewAssigneeUserId { get; set; }
    public DateTimeOffset? PreviousDueAt { get; set; }
    public DateTimeOffset? NewDueAt { get; set; }
    public string? PreviousDecision { get; set; }
    public string? NewDecision { get; set; }
    public string? Notes { get; set; }
}
