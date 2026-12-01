using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261117170000_AsaasSubscriptionCheckout")]
public sealed class AsaasSubscriptionCheckout : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "BillingCustomerId", table: "Organizations", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ProviderSubscriptionId", table: "Subscriptions", type: "text", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_Subscriptions_ProviderSubscriptionId", table: "Subscriptions", column: "ProviderSubscriptionId", unique: true);

        migrationBuilder.CreateTable(
            name: "BillingCheckoutAttempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                ExternalReference = table.Column<string>(type: "text", nullable: false),
                ProviderCheckoutId = table.Column<string>(type: "text", nullable: true),
                ProviderCustomerId = table.Column<string>(type: "text", nullable: true),
                ProviderSubscriptionId = table.Column<string>(type: "text", nullable: true),
                CheckoutUrl = table.Column<string>(type: "text", nullable: true),
                Status = table.Column<string>(type: "text", nullable: false),
                Amount = table.Column<decimal>(type: "numeric", nullable: false),
                PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_BillingCheckoutAttempts", x => x.Id));

        migrationBuilder.CreateTable(
            name: "BillingWebhookEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProviderEventId = table.Column<string>(type: "text", nullable: false),
                EventType = table.Column<string>(type: "text", nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_BillingWebhookEvents", x => x.Id));

        migrationBuilder.CreateIndex(name: "IX_BillingCheckoutAttempts_OrganizationId_CreatedAt", table: "BillingCheckoutAttempts", columns: new[] { "OrganizationId", "CreatedAt" });
        migrationBuilder.CreateIndex(name: "IX_BillingCheckoutAttempts_ExternalReference", table: "BillingCheckoutAttempts", column: "ExternalReference", unique: true);
        migrationBuilder.CreateIndex(name: "IX_BillingCheckoutAttempts_ProviderCheckoutId", table: "BillingCheckoutAttempts", column: "ProviderCheckoutId", unique: true);
        migrationBuilder.CreateIndex(name: "IX_BillingCheckoutAttempts_ProviderCustomerId", table: "BillingCheckoutAttempts", column: "ProviderCustomerId");
        migrationBuilder.CreateIndex(name: "IX_BillingWebhookEvents_ProviderEventId", table: "BillingWebhookEvents", column: "ProviderEventId", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BillingCheckoutAttempts");
        migrationBuilder.DropTable(name: "BillingWebhookEvents");
        migrationBuilder.DropColumn(name: "BillingCustomerId", table: "Organizations");
        migrationBuilder.DropIndex(name: "IX_Subscriptions_ProviderSubscriptionId", table: "Subscriptions");
        migrationBuilder.DropColumn(name: "ProviderSubscriptionId", table: "Subscriptions");
    }
}
