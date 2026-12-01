using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261130120000_ConsultationRunReports")]
public sealed class ConsultationRunReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Recommendation", table: "FiscalConsultationItems", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(name: "EvidenceType", table: "FiscalConsultationItems", type: "text", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Recommendation", table: "FiscalConsultationItems");
        migrationBuilder.DropColumn(name: "EvidenceType", table: "FiscalConsultationItems");
    }
}
