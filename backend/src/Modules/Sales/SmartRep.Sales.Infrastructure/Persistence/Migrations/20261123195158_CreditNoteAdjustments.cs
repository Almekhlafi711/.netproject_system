using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditNoteAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CreditedAmount",
                schema: "sales",
                table: "Invoices",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "AppliedToInvoice",
                schema: "sales",
                table: "CreditNotes",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "IssuedByName",
                schema: "sales",
                table: "CreditNotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CreditNotes_InvoiceId",
                schema: "sales",
                table: "CreditNotes",
                column: "InvoiceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CreditNotes_InvoiceId",
                schema: "sales",
                table: "CreditNotes");

            migrationBuilder.DropColumn(
                name: "CreditedAmount",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "AppliedToInvoice",
                schema: "sales",
                table: "CreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuedByName",
                schema: "sales",
                table: "CreditNotes");
        }
    }
}
