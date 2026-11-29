using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_Kind",
                schema: "inv",
                table: "Transfers",
                sql: "[Kind] IN (N'Loading', N'Transfer', N'Return')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers",
                sql: "[Status] IN (N'InTransit', N'Received', N'PendingVariance', N'Settled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TransferLines_Quantities",
                schema: "inv",
                table: "TransferLines",
                sql: "[Dispatched] >= 0 AND ([Received] IS NULL OR [Received] >= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Requests_Status",
                schema: "inv",
                table: "Requests",
                sql: "[Status] IN (N'Submitted', N'Loaded', N'Rejected', N'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RequestLines_Quantity",
                schema: "inv",
                table: "RequestLines",
                sql: "[Quantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Movements_Type",
                schema: "inv",
                table: "Movements",
                sql: "[Type] IN (N'Opening', N'TransferOut', N'TransferIn', N'Sale', N'Return', N'Adjustment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Locations_Kind",
                schema: "inv",
                table: "Locations",
                sql: "[Kind] IN (N'Warehouse', N'Van')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Counts_Status",
                schema: "inv",
                table: "Counts",
                sql: "[Status] IN (N'Submitted', N'Approved', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CountLines_CountedQuantity",
                schema: "inv",
                table: "CountLines",
                sql: "[CountedQuantity] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_Kind",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TransferLines_Quantities",
                schema: "inv",
                table: "TransferLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Requests_Status",
                schema: "inv",
                table: "Requests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RequestLines_Quantity",
                schema: "inv",
                table: "RequestLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Movements_Type",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Locations_Kind",
                schema: "inv",
                table: "Locations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Counts_Status",
                schema: "inv",
                table: "Counts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CountLines_CountedQuantity",
                schema: "inv",
                table: "CountLines");
        }
    }
}
