using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261117120000_PlanMonitoringCadence")]
public sealed class PlanMonitoringCadence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MonitoringIntervalMinutes",
            table: "Plans",
            type: "integer",
            nullable: true);

        migrationBuilder.Sql("""
            UPDATE "Plans"
            SET "AutomatedMonitoring" = TRUE,
                "MonitoringIntervalMinutes" = CASE "Code"
                    WHEN 'trial' THEN 1440
                    WHEN 'free' THEN 10080
                    WHEN 'professional' THEN 720
                    WHEN 'office' THEN 360
                    ELSE 10080
                END;
            """);

        migrationBuilder.AlterColumn<int>(
            name: "MonitoringIntervalMinutes",
            table: "Plans",
            type: "integer",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Plans_MonitoringIntervalMinutes",
            table: "Plans",
            sql: "\"MonitoringIntervalMinutes\" > 0");

        migrationBuilder.Sql("""
            UPDATE "Companies" AS c
            SET "NextConsultationAt" = CASE
                WHEN c."LastConsultedAt" IS NULL THEN now()
                ELSE GREATEST(now(), c."LastConsultedAt" + make_interval(mins => p."MonitoringIntervalMinutes"))
            END
            FROM "Subscriptions" AS s
            JOIN "Plans" AS p ON p."Id" = s."PlanId"
            WHERE s."OrganizationId" = c."OrganizationId"
              AND c."Status" = 1
              AND s."Status" IN (1, 2, 3)
              AND (s."Status" <> 1 OR s."TrialEndsAt" IS NULL OR s."TrialEndsAt" > now());
            """);

        migrationBuilder.DropColumn(
            name: "MonitoringFrequency",
            table: "Companies");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_Plans_MonitoringIntervalMinutes",
            table: "Plans");

        migrationBuilder.DropColumn(
            name: "MonitoringIntervalMinutes",
            table: "Plans");

        migrationBuilder.AddColumn<int>(
            name: "MonitoringFrequency",
            table: "Companies",
            type: "integer",
            nullable: false,
            defaultValue: 7);

        migrationBuilder.Sql("""
            UPDATE "Plans"
            SET "AutomatedMonitoring" = CASE "Code"
                WHEN 'professional' THEN TRUE
                WHEN 'office' THEN TRUE
                ELSE FALSE
            END;
            """);
    }
}
