namespace FiscalGuard.Domain;

public sealed class RegulatoryRadarRun : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public DateTimeOffset SourceDataGeneratedAt { get; set; }
    public bool FromCache { get; set; }
    public bool Success { get; set; }
    public int DocumentsEvaluated { get; set; }
    public int CompanyMatches { get; set; }
    public string? Error { get; set; }
    public string? SnapshotJson { get; set; }
    public ICollection<RegulatoryMatchObservation> Observations { get; set; } = new List<RegulatoryMatchObservation>();
}
