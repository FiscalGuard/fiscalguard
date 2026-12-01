using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommercialPlanTiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000003"),
                column: "CnpjLimit",
                value: 75);

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000004"),
                column: "Name",
                value: "Escritório");

            migrationBuilder.InsertData(
                table: "Plans",
                columns: new[] { "Id", "AutomatedMonitoring", "CnpjLimit", "Code", "CreatedAt", "EmailAlerts", "FullHistory", "MonitoringIntervalMinutes", "Name", "TrialDays", "UpdatedAt", "UserLimit" },
                values: new object[] { new Guid("10000000-0000-0000-0000-000000000005"), true, 20, "essential", new DateTimeOffset(new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, true, 1440, "Essencial", 0, new DateTimeOffset(new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 3 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000005"));

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000003"),
                column: "CnpjLimit",
                value: 50);

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000004"),
                column: "Name",
                value: "Escritorio");
        }
    }
}
