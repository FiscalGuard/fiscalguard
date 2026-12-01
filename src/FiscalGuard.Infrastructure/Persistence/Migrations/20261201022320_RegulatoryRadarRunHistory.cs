using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

public partial class RegulatoryRadarRunHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RegulatoryRadarRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                SourceDataGeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FromCache = table.Column<bool>(type: "boolean", nullable: false),
                Success = table.Column<bool>(type: "boolean", nullable: false),
                DocumentsEvaluated = table.Column<int>(type: "integer", nullable: false),
                CompanyMatches = table.Column<int>(type: "integer", nullable: false),
                Error = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_RegulatoryRadarRuns", x => x.Id));

        migrationBuilder.CreateTable(
            name: "RegulatoryMatchObservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                RegulatoryRadarRunId = table.Column<Guid>(type: "uuid", nullable: false),
                RegulatoryDocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                Reason = table.Column<string>(type: "text", nullable: false),
                MatchedTerms = table.Column<string>(type: "text", nullable: false),
                Score = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RegulatoryMatchObservations", x => x.Id);
                table.ForeignKey("FK_RegulatoryMatchObservations_Companies_CompanyId", x => x.CompanyId, "Companies", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_RegulatoryMatchObservations_RegulatoryDocuments_RegulatoryDocumentId", x => x.RegulatoryDocumentId, "RegulatoryDocuments", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_RegulatoryMatchObservations_RegulatoryRadarRuns_RegulatoryRadarRunId", x => x.RegulatoryRadarRunId, "RegulatoryRadarRuns", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex("IX_RegulatoryRadarRuns_OrganizationId_StartedAt", "RegulatoryRadarRuns", new[] { "OrganizationId", "StartedAt" });
        migrationBuilder.CreateIndex("IX_RegulatoryMatchObservations_CompanyId", "RegulatoryMatchObservations", "CompanyId");
        migrationBuilder.CreateIndex("IX_RegulatoryMatchObservations_RegulatoryDocumentId", "RegulatoryMatchObservations", "RegulatoryDocumentId");
        migrationBuilder.CreateIndex("IX_RegulatoryMatchObservations_OrganizationId_CompanyId_RegulatoryRadarRunId", "RegulatoryMatchObservations", new[] { "OrganizationId", "CompanyId", "RegulatoryRadarRunId" });
        migrationBuilder.CreateIndex("IX_RegulatoryMatchObservations_RegulatoryRadarRunId_RegulatoryDocumentId_CompanyId", "RegulatoryMatchObservations", new[] { "RegulatoryRadarRunId", "RegulatoryDocumentId", "CompanyId" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "RegulatoryMatchObservations");
        migrationBuilder.DropTable(name: "RegulatoryRadarRuns");
    }
}
