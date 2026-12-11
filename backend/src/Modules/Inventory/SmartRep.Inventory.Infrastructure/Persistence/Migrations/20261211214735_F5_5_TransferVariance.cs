using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F5_5_TransferVariance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Movements_Type",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Locations_Kind",
                schema: "inv",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "SettledById",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.AddColumn<int>(
                name: "Round",
                schema: "inv",
                table: "Transfers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Entered",
                schema: "inv",
                table: "TransferLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // البيانات القائمة (F5.5): ما استُلم قبل هذا التغيير دخل الوجهة بحركته، فيُسجَّل «ما دخل» = المستلم (≤ المصروف)،
            // وجولة العدّ الأولى. والفرق المعلّق بالمسار القديم لا سبب له ولا إفادة، فيعود «إعادة عدّ» ليمر بالمسار الجديد،
            // ولا ينزل العدّ الجديد عما دخل. لا تُنشأ حركة هنا ولا يتغير رصيد.
            migrationBuilder.Sql("""
                UPDATE l SET [Entered] = CASE WHEN l.[Received] > l.[Dispatched] THEN l.[Dispatched] ELSE l.[Received] END
                FROM [inv].[TransferLines] l
                JOIN [inv].[Transfers] t ON t.[Id] = l.[StockTransferId]
                WHERE l.[Received] IS NOT NULL AND t.[Status] IN (N'Received', N'PendingVariance', N'Settled');

                UPDATE [inv].[Transfers] SET [Round] = 1 WHERE [ReceivedById] IS NOT NULL;
                UPDATE [inv].[Transfers] SET [Status] = N'Recount' WHERE [Status] = N'PendingVariance';
                """);

            migrationBuilder.CreateTable(
                name: "TransferVariances",
                schema: "inv",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TransferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransferNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    FromLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ToLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BusinessDay = table.Column<DateOnly>(type: "date", nullable: false),
                    DocumentValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    SenderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ReceiverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceiverName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ReceiveNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CustodyHolderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustodyHolderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FollowUp = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StatementPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StatementPartyName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    StatementStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StatementNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StatementRequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StatementDueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StatementAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResponsibilityStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ResponsibilityNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    FinancialLiability = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Evaluation = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DecidedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SettledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_TransferVariances", x => x.Id);
                    table.CheckConstraint("CK_TransferVariances_DocumentValue", "[DocumentValue] >= 0");
                    table.CheckConstraint("CK_TransferVariances_FinancialLiability", "[FinancialLiability] = N'Undetermined'");
                    table.CheckConstraint("CK_TransferVariances_FollowUp", "[FollowUp] IN (N'None', N'Sender', N'Approver', N'Receiver')");
                    table.CheckConstraint("CK_TransferVariances_Responsibility", "([ResponsibilityStatus] = N'Determined' AND [Status] IN (N'AutoSettled', N'Settled')) OR ([ResponsibilityStatus] = N'Undetermined' AND [Status] NOT IN (N'AutoSettled', N'Settled'))");
                    table.CheckConstraint("CK_TransferVariances_ResponsibilityStatus", "[ResponsibilityStatus] IN (N'Undetermined', N'Determined')");
                    table.CheckConstraint("CK_TransferVariances_StatementStatus", "[StatementStatus] IN (N'NotRequested', N'Requested', N'Confirmed', N'Contested', N'NoResponse')");
                    table.CheckConstraint("CK_TransferVariances_Status", "[Status] IN (N'AutoSettled', N'AwaitingStatement', N'AwaitingApproval', N'Settled', N'SettlementFailed', N'SentToRecount')");
                });

            migrationBuilder.CreateTable(
                name: "TransferVarianceLines",
                schema: "inv",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransferVarianceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Dispatched = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Reported = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Shortage = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Overage = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Place = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Condition = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ClaimedAgainst = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attribution = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    UnknownSource = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransferVarianceLines", x => x.Id);
                    table.CheckConstraint("CK_TransferVarianceLines_Attribution", "[Attribution] IN (N'None', N'TransferVariance', N'SourceToDestination', N'Destination')");
                    table.CheckConstraint("CK_TransferVarianceLines_ClaimedAgainst", "[ClaimedAgainst] IN (N'Sender', N'Undetermined')");
                    table.CheckConstraint("CK_TransferVarianceLines_Condition", "[Condition] IN (N'Unverified', N'Damaged', N'Missing', N'Sound')");
                    table.CheckConstraint("CK_TransferVarianceLines_Place", "[Place] IN (N'Unknown', N'Source', N'Destination')");
                    table.CheckConstraint("CK_TransferVarianceLines_Quantities", "[Dispatched] >= 0 AND [Reported] >= 0 AND [Shortage] >= 0 AND [Overage] >= 0 AND ([Shortage] = 0 OR [Overage] = 0) AND [Shortage] + [Overage] > 0 AND [UnitCost] >= 0");
                    table.CheckConstraint("CK_TransferVarianceLines_Reason", "[Reason] IN (N'ShortDispatched', N'Damaged', N'Lost', N'OverDispatched')");
                    table.ForeignKey(
                        name: "FK_TransferVarianceLines_TransferVariances_TransferVarianceId",
                        column: x => x.TransferVarianceId,
                        principalSchema: "inv",
                        principalTable: "TransferVariances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers",
                sql: "[Status] IN (N'InTransit', N'Received', N'PendingVariance', N'Settled', N'Recount')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TransferLines_Entered",
                schema: "inv",
                table: "TransferLines",
                sql: "[Entered] >= 0 AND [Entered] <= [Dispatched] AND ([Received] IS NULL OR [Entered] <= [Received])");

            migrationBuilder.CreateIndex(
                name: "UX_Movements_TransferVarianceOnce",
                schema: "inv",
                table: "Movements",
                columns: new[] { "DocumentId", "LocationId", "ProductId" },
                unique: true,
                filter: "[DocumentKind] = N'TransferVariance'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Movements_Type",
                schema: "inv",
                table: "Movements",
                sql: "[Type] IN (N'Opening', N'TransferOut', N'TransferIn', N'Sale', N'Return', N'Adjustment', N'Variance')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Locations_Kind",
                schema: "inv",
                table: "Locations",
                sql: "[Kind] IN (N'Warehouse', N'Van', N'Variance')");

            migrationBuilder.CreateIndex(
                name: "IX_TransferVarianceLines_TransferVarianceId_ProductId",
                schema: "inv",
                table: "TransferVarianceLines",
                columns: new[] { "TransferVarianceId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransferVariances_CompanyId_CreatedAtUtc",
                schema: "inv",
                table: "TransferVariances",
                columns: new[] { "CompanyId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TransferVariances_ReceiverId_BusinessDay_Status",
                schema: "inv",
                table: "TransferVariances",
                columns: new[] { "ReceiverId", "BusinessDay", "Status" })
                .Annotation("SqlServer:Include", new[] { "DocumentValue" });

            migrationBuilder.CreateIndex(
                name: "IX_TransferVariances_Status_StatementDueAtUtc",
                schema: "inv",
                table: "TransferVariances",
                columns: new[] { "Status", "StatementDueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TransferVariances_ToLocationId_Status",
                schema: "inv",
                table: "TransferVariances",
                columns: new[] { "ToLocationId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TransferVariances_TransferId_Round",
                schema: "inv",
                table: "TransferVariances",
                columns: new[] { "TransferId", "Round" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TransferVarianceLines",
                schema: "inv");

            migrationBuilder.DropTable(
                name: "TransferVariances",
                schema: "inv");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.Sql("UPDATE [inv].[Transfers] SET [Status] = N'PendingVariance' WHERE [Status] = N'Recount';");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TransferLines_Entered",
                schema: "inv",
                table: "TransferLines");

            migrationBuilder.DropIndex(
                name: "UX_Movements_TransferVarianceOnce",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Movements_Type",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Locations_Kind",
                schema: "inv",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "Round",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "Entered",
                schema: "inv",
                table: "TransferLines");

            migrationBuilder.AddColumn<Guid>(
                name: "SettledById",
                schema: "inv",
                table: "Transfers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers",
                sql: "[Status] IN (N'InTransit', N'Received', N'PendingVariance', N'Settled')");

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
        }
    }
}
