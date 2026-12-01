using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261117150000_IssueCaseManagement")]
public sealed class IssueCaseManagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DueAt", table: "FiscalIssues", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "Decision", table: "FiscalIssues", type: "text", nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Action", table: "FiscalIssueHistory", type: "text", nullable: false, defaultValue: "status_changed");
        migrationBuilder.AddColumn<Guid>(
            name: "ActorUserId", table: "FiscalIssueHistory", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "PreviousAssigneeUserId", table: "FiscalIssueHistory", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "NewAssigneeUserId", table: "FiscalIssueHistory", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PreviousDueAt", table: "FiscalIssueHistory", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "NewDueAt", table: "FiscalIssueHistory", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "PreviousDecision", table: "FiscalIssueHistory", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "NewDecision", table: "FiscalIssueHistory", type: "text", nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_FiscalIssues_OrganizationId_DueAt",
            table: "FiscalIssues",
            columns: new[] { "OrganizationId", "DueAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_FiscalIssues_OrganizationId_DueAt", table: "FiscalIssues");
        migrationBuilder.DropColumn(name: "DueAt", table: "FiscalIssues");
        migrationBuilder.DropColumn(name: "Decision", table: "FiscalIssues");
        migrationBuilder.DropColumn(name: "Action", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "ActorUserId", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "PreviousAssigneeUserId", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "NewAssigneeUserId", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "PreviousDueAt", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "NewDueAt", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "PreviousDecision", table: "FiscalIssueHistory");
        migrationBuilder.DropColumn(name: "NewDecision", table: "FiscalIssueHistory");
    }
}
