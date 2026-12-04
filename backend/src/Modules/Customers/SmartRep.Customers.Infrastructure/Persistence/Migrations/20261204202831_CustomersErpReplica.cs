using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomersErpReplica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "crm",
                table: "Customers",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceModifiedAtUtc",
                schema: "crm",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceSystem",
                schema: "crm",
                table: "Customers",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedAtUtc",
                schema: "crm",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Customers_External",
                schema: "crm",
                table: "Customers",
                columns: new[] { "CompanyId", "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Customers_External",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "SourceModifiedAtUtc",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "SourceSystem",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "SyncedAtUtc",
                schema: "crm",
                table: "Customers");
        }
    }
}
