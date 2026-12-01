using FiscalGuard.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FiscalGuard.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FiscalGuardDbContext))]
[Migration("20261110120000_ProductionHardening")]
public sealed class ProductionHardening : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "SessionId",
            table: "RefreshTokens",
            type: "uuid",
            nullable: true);

        migrationBuilder.Sql("UPDATE \"RefreshTokens\" SET \"SessionId\" = \"Id\" WHERE \"SessionId\" IS NULL;");

        migrationBuilder.AlterColumn<Guid>(
            name: "SessionId",
            table: "RefreshTokens",
            type: "uuid",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_SessionId_RevokedAt",
            table: "RefreshTokens",
            columns: new[] { "SessionId", "RevokedAt" });

        migrationBuilder.AddColumn<long>(
            name: "ConcurrencyVersion",
            table: "Companies",
            type: "bigint",
            nullable: true);

        migrationBuilder.Sql("UPDATE \"Companies\" SET \"ConcurrencyVersion\" = 1 WHERE \"ConcurrencyVersion\" IS NULL;");

        migrationBuilder.AlterColumn<long>(
            name: "ConcurrencyVersion",
            table: "Companies",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_SessionId_RevokedAt",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "SessionId",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "ConcurrencyVersion",
            table: "Companies");
    }
}
