using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Api.Migrations
{
    /// <inheritdoc />
    public partial class PaymentConsistency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CheckoutId",
                table: "Orders",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "Orders",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "Pending");

            // Hand-written: existing orders get the status of their latest payment attempt
            // (this is what the API showed before the column existed). Orders without attempts stay "Pending".
            migrationBuilder.Sql("""
                UPDATE "Orders"
                SET "PaymentStatus" = COALESCE(
                    (SELECT "p"."PaymentStatus" FROM "Payments" AS "p"
                     WHERE "p"."OrderId" = "Orders"."Id"
                     ORDER BY "p"."Id" DESC LIMIT 1),
                    'Pending');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_OrderId_Pending",
                table: "Payments",
                column: "OrderId",
                unique: true,
                filter: "\"PaymentStatus\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_UserId_CheckoutId",
                table: "Orders",
                columns: new[] { "UserId", "CheckoutId" },
                unique: true,
                filter: "\"CheckoutId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_OrderId_Pending",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Orders_UserId_CheckoutId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CheckoutId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "Orders");
        }
    }
}
