using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Distribution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Shipments_Cost",
                schema: "dist",
                table: "Shipments",
                sql: "[Cost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReturnLines_Quantity",
                schema: "dist",
                table: "ReturnLines",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Receipts_Amount",
                schema: "dist",
                table: "Receipts",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceiptAllocations_Amount",
                schema: "dist",
                table: "ReceiptAllocations",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Amounts",
                schema: "dist",
                table: "Orders",
                sql: "[Gross] >= 0 AND [TradeDiscount] >= 0 AND [Tax] >= 0 AND [Total] >= 0 AND [Paid] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Status",
                schema: "dist",
                table: "Orders",
                sql: "[Status] IN (N'PendingApproval', N'Posted', N'Rejected', N'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderLines_Quantity",
                schema: "dist",
                table: "OrderLines",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderLines_ReturnedQuantity",
                schema: "dist",
                table: "OrderLines",
                sql: "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [Quantity]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Campaigns_Period",
                schema: "dist",
                table: "Campaigns",
                sql: "[EndDate] >= [StartDate] AND [Cost] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Shipments_Cost",
                schema: "dist",
                table: "Shipments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReturnLines_Quantity",
                schema: "dist",
                table: "ReturnLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Receipts_Amount",
                schema: "dist",
                table: "Receipts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceiptAllocations_Amount",
                schema: "dist",
                table: "ReceiptAllocations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Amounts",
                schema: "dist",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Status",
                schema: "dist",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderLines_Quantity",
                schema: "dist",
                table: "OrderLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderLines_ReturnedQuantity",
                schema: "dist",
                table: "OrderLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Campaigns_Period",
                schema: "dist",
                table: "Campaigns");
        }
    }
}
