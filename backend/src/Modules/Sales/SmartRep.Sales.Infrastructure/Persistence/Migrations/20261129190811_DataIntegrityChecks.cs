using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Returns_Status",
                schema: "sales",
                table: "Returns",
                sql: "[Status] IN (N'PendingApproval', N'Posted', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReturnLines_Condition",
                schema: "sales",
                table: "ReturnLines",
                sql: "[Condition] IN (N'Sound', N'Damaged')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReturnLines_Quantity",
                schema: "sales",
                table: "ReturnLines",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Receipts_Amount",
                schema: "sales",
                table: "Receipts",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Receipts_Method",
                schema: "sales",
                table: "Receipts",
                sql: "[Method] IN (N'Cash', N'Cheque', N'BankTransfer')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceiptAllocations_Amount",
                schema: "sales",
                table: "ReceiptAllocations",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Amounts",
                schema: "sales",
                table: "Invoices",
                sql: "[GrossAmount] >= 0 AND [DiscountAmount] >= 0 AND [NetAmount] >= 0 AND [TaxAmount] >= 0 AND [Total] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_PaidAmount",
                schema: "sales",
                table: "Invoices",
                sql: "[PaidAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_PaymentType",
                schema: "sales",
                table: "Invoices",
                sql: "[PaymentType] IN (N'Cash', N'Credit')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Status",
                schema: "sales",
                table: "Invoices",
                sql: "[Status] IN (N'PendingApproval', N'Posted', N'Rejected', N'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvoiceLines_Amounts",
                schema: "sales",
                table: "InvoiceLines",
                sql: "[UnitPrice] >= 0 AND [NetAmount] >= 0 AND [TaxAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvoiceLines_DiscountPercent",
                schema: "sales",
                table: "InvoiceLines",
                sql: "[DiscountPercent] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvoiceLines_Quantity",
                schema: "sales",
                table: "InvoiceLines",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvoiceLines_ReturnedQuantity",
                schema: "sales",
                table: "InvoiceLines",
                sql: "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InvoiceLines_TaxRate",
                schema: "sales",
                table: "InvoiceLines",
                sql: "[TaxRate] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditNotes_Amount",
                schema: "sales",
                table: "CreditNotes",
                sql: "[Amount] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Returns_Status",
                schema: "sales",
                table: "Returns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReturnLines_Condition",
                schema: "sales",
                table: "ReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReturnLines_Quantity",
                schema: "sales",
                table: "ReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Receipts_Amount",
                schema: "sales",
                table: "Receipts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Receipts_Method",
                schema: "sales",
                table: "Receipts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceiptAllocations_Amount",
                schema: "sales",
                table: "ReceiptAllocations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Amounts",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_PaidAmount",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_PaymentType",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Status",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvoiceLines_Amounts",
                schema: "sales",
                table: "InvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvoiceLines_DiscountPercent",
                schema: "sales",
                table: "InvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvoiceLines_Quantity",
                schema: "sales",
                table: "InvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvoiceLines_ReturnedQuantity",
                schema: "sales",
                table: "InvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InvoiceLines_TaxRate",
                schema: "sales",
                table: "InvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CreditNotes_Amount",
                schema: "sales",
                table: "CreditNotes");
        }
    }
}
