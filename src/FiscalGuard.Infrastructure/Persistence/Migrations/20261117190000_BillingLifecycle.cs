using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261117190000_BillingLifecycle")]
public sealed class BillingLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(name: "PastDueSince", table: "Subscriptions", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(name: "CancellationRequestedAt", table: "Subscriptions", type: "timestamp with time zone", nullable: true);

        migrationBuilder.CreateTable(
            name: "BillingPayments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                ProviderPaymentId = table.Column<string>(type: "text", nullable: false),
                ProviderSubscriptionId = table.Column<string>(type: "text", nullable: true),
                Amount = table.Column<decimal>(type: "numeric", nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                ProviderCreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Status = table.Column<string>(type: "text", nullable: false),
                BillingType = table.Column<string>(type: "text", nullable: true),
                InvoiceUrl = table.Column<string>(type: "text", nullable: true),
                BankSlipUrl = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_BillingPayments", x => x.Id));

        migrationBuilder.CreateIndex(name: "IX_BillingPayments_OrganizationId_DueDate", table: "BillingPayments", columns: new[] { "OrganizationId", "DueDate" });
        migrationBuilder.CreateIndex(name: "IX_BillingPayments_ProviderPaymentId", table: "BillingPayments", column: "ProviderPaymentId", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BillingPayments");
        migrationBuilder.DropColumn(name: "PastDueSince", table: "Subscriptions");
        migrationBuilder.DropColumn(name: "CancellationRequestedAt", table: "Subscriptions");
    }
}
