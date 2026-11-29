using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CreditHold",
                schema: "crm",
                table: "Partners",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreditHoldAtUtc",
                schema: "crm",
                table: "Partners",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditHoldReason",
                schema: "crm",
                table: "Partners",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CreditHold",
                schema: "crm",
                table: "Customers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreditHoldAtUtc",
                schema: "crm",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditHoldReason",
                schema: "crm",
                table: "Customers",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreditHold",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropColumn(
                name: "CreditHoldAtUtc",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropColumn(
                name: "CreditHoldReason",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropColumn(
                name: "CreditHold",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CreditHoldAtUtc",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CreditHoldReason",
                schema: "crm",
                table: "Customers");
        }
    }
}
