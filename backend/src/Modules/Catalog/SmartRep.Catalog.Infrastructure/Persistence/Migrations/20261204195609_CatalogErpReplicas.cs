using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatalogErpReplicas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CategoryCode",
                schema: "catalog",
                table: "Products",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "catalog",
                table: "Products",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceModifiedAtUtc",
                schema: "catalog",
                table: "Products",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceSystem",
                schema: "catalog",
                table: "Products",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StandardCostChangedAtUtc",
                schema: "catalog",
                table: "Products",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedAtUtc",
                schema: "catalog",
                table: "Products",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "catalog",
                table: "PriceLists",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceModifiedAtUtc",
                schema: "catalog",
                table: "PriceLists",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceSystem",
                schema: "catalog",
                table: "PriceLists",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedAtUtc",
                schema: "catalog",
                table: "PriceLists",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProductCategories",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ExternalId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    SourceSystem = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    SyncedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SourceModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductCategories", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Products_CompanyId_CategoryCode",
                schema: "catalog",
                table: "Products",
                columns: new[] { "CompanyId", "CategoryCode" });

            migrationBuilder.CreateIndex(
                name: "UX_Products_External",
                schema: "catalog",
                table: "Products",
                columns: new[] { "CompanyId", "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PriceLists_External",
                schema: "catalog",
                table: "PriceLists",
                columns: new[] { "CompanyId", "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCategories_CompanyId_Code",
                schema: "catalog",
                table: "ProductCategories",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ProductCategories_External",
                schema: "catalog",
                table: "ProductCategories",
                columns: new[] { "CompanyId", "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductCategories",
                schema: "catalog");

            migrationBuilder.DropIndex(
                name: "IX_Products_CompanyId_CategoryCode",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "UX_Products_External",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "UX_PriceLists_External",
                schema: "catalog",
                table: "PriceLists");

            migrationBuilder.DropColumn(
                name: "CategoryCode",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SourceModifiedAtUtc",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SourceSystem",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "StandardCostChangedAtUtc",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SyncedAtUtc",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "catalog",
                table: "PriceLists");

            migrationBuilder.DropColumn(
                name: "SourceModifiedAtUtc",
                schema: "catalog",
                table: "PriceLists");

            migrationBuilder.DropColumn(
                name: "SourceSystem",
                schema: "catalog",
                table: "PriceLists");

            migrationBuilder.DropColumn(
                name: "SyncedAtUtc",
                schema: "catalog",
                table: "PriceLists");
        }
    }
}
