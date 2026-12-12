using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F7_1_DocumentIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DocumentId",
                schema: "sales",
                table: "Returns",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SourceHash",
                schema: "sales",
                table: "Returns",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DocumentId",
                schema: "sales",
                table: "Receipts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SourceHash",
                schema: "sales",
                table: "Receipts",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DocumentId",
                schema: "sales",
                table: "Invoices",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "SourceHash",
                schema: "sales",
                table: "Invoices",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            // المستندات القائمة (قبل F7.1) هويتها معرّفها، فيصح القيد الفريد عليها
            migrationBuilder.Sql("""
                UPDATE [sales].[Invoices] SET [DocumentId] = [Id];
                UPDATE [sales].[Receipts] SET [DocumentId] = [Id];
                UPDATE [sales].[Returns] SET [DocumentId] = [Id];
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Returns_CompanyId_DocumentId",
                schema: "sales",
                table: "Returns",
                columns: new[] { "CompanyId", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_CompanyId_DocumentId",
                schema: "sales",
                table: "Receipts",
                columns: new[] { "CompanyId", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_CompanyId_DocumentId",
                schema: "sales",
                table: "Invoices",
                columns: new[] { "CompanyId", "DocumentId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Returns_CompanyId_DocumentId",
                schema: "sales",
                table: "Returns");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_CompanyId_DocumentId",
                schema: "sales",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_CompanyId_DocumentId",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "DocumentId",
                schema: "sales",
                table: "Returns");

            migrationBuilder.DropColumn(
                name: "SourceHash",
                schema: "sales",
                table: "Returns");

            migrationBuilder.DropColumn(
                name: "DocumentId",
                schema: "sales",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "SourceHash",
                schema: "sales",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "DocumentId",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SourceHash",
                schema: "sales",
                table: "Invoices");
        }
    }
}
