using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Api.Migrations
{
    /// <inheritdoc />
    // Hand-edited after scaffolding so existing data stays valid:
    //  - existing users stay active (the scaffolded default would have deactivated everyone);
    //  - CreatedAtUtc is back-filled from the user's first order, or the migration time;
    //  - the Admin and Customer roles are created in AspNetRoles if missing, and every user
    //    without a role is linked to Customer through AspNetUserRoles.
    public partial class UserManagement : Migration
    {
        // EF Core stores Guids in SQLite as upper-case TEXT, so these literals match what Identity queries for.
        private const string AdminRoleId = "6F0B1C1E-2D3A-4C5B-8E9F-0A1B2C3D4E01";
        private const string CustomerRoleId = "6F0B1C1E-2D3A-4C5B-8E9F-0A1B2C3D4E02";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "AspNetUsers",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "AspNetUsers",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" SET "CreatedAtUtc" = COALESCE(
                    (SELECT MIN("CreatedAtUtc") FROM "Orders" WHERE "Orders"."UserId" = "AspNetUsers"."Id"),
                    strftime('%Y-%m-%d %H:%M:%S', 'now') || '+00:00');
                """);

            migrationBuilder.Sql($"""
                INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
                SELECT '{AdminRoleId}', 'Admin', 'ADMIN', 'seeded-by-UserManagement-migration'
                WHERE NOT EXISTS (SELECT 1 FROM "AspNetRoles" WHERE "NormalizedName" = 'ADMIN');
                """);

            migrationBuilder.Sql($"""
                INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
                SELECT '{CustomerRoleId}', 'Customer', 'CUSTOMER', 'seeded-by-UserManagement-migration'
                WHERE NOT EXISTS (SELECT 1 FROM "AspNetRoles" WHERE "NormalizedName" = 'CUSTOMER');
                """);

            migrationBuilder.Sql("""
                INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
                SELECT u."Id", r."Id"
                FROM "AspNetUsers" u
                CROSS JOIN "AspNetRoles" r
                WHERE r."NormalizedName" = 'CUSTOMER'
                  AND NOT EXISTS (SELECT 1 FROM "AspNetUserRoles" ur WHERE ur."UserId" = u."Id");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removing the role also removes its AspNetUserRoles links (cascade delete).
            migrationBuilder.Sql("""DELETE FROM "AspNetRoles" WHERE "NormalizedName" = 'CUSTOMER';""");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "AspNetUsers");
        }
    }
}
