using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ECommerce.Api.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryCountries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CountryCode",
                table: "Orders",
                type: "TEXT",
                maxLength: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeliveryCountries",
                columns: table => new
                {
                    CountryCode = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Fee = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    FreeDeliveryThreshold = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    DeliveryEstimate = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryCountries", x => x.CountryCode);
                });

            migrationBuilder.InsertData(
                table: "DeliveryCountries",
                columns: new[] { "CountryCode", "DeliveryEstimate", "Fee", "FreeDeliveryThreshold", "IsActive", "Name", "SortOrder" },
                values: new object[,]
                {
                    { "AE", "5–8 business days", 450m, 15000m, true, "United Arab Emirates", 2 },
                    { "EG", "2–5 business days", 75m, 3000m, true, "Egypt", 0 },
                    { "JO", "4–7 business days", 350m, null, true, "Jordan", 5 },
                    { "KW", "6–9 business days", 500m, null, true, "Kuwait", 3 },
                    { "QA", "6–9 business days", 500m, null, true, "Qatar", 4 },
                    { "SA", "5–8 business days", 450m, 15000m, true, "Saudi Arabia", 1 }
                });

            // Hand-written: earlier orders stored the country as free text (the form defaulted to "Egypt").
            // Give those a code too; any other text keeps CountryCode null and is shown as it was typed.
            migrationBuilder.Sql("""
                UPDATE "Orders" SET "CountryCode" = 'EG'
                WHERE "CountryCode" IS NULL AND lower(trim("Country")) = 'egypt';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeliveryCountries");

            migrationBuilder.DropColumn(
                name: "CountryCode",
                table: "Orders");
        }
    }
}
