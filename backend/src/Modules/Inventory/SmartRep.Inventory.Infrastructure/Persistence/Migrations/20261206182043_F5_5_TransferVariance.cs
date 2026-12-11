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

            migrationBuilder.AddColumn<DateTime>(
                name: "RecountAtUtc",
                schema: "inv",
                table: "Transfers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecountNote",
                schema: "inv",
                table: "Transfers",
                type: "nvarchar(800)",
                maxLength: 800,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleId",
                schema: "inv",
                table: "Transfers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsibleName",
                schema: "inv",
                table: "Transfers",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VarianceReason",
                schema: "inv",
                table: "Transfers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleId",
                schema: "inv",
                table: "Movements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsibleName",
                schema: "inv",
                table: "Movements",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers",
                sql: "[Status] IN (N'InTransit', N'Received', N'PendingVariance', N'Settled', N'Recount')");

            // فروق معلّقة من قبل F5.5 بلا سبب ولا طلب اعتماد (والاعتماد الخاص القديم أُزيل): تعود لمستلمها ليعيد العدّ بسببه،
            // فيمر فرقها بحد التسامح ومركز الاعتمادات كغيره
            migrationBuilder.Sql(
                """
                UPDATE inv.Transfers
                SET Status = N'Recount', RecountAtUtc = SYSUTCDATETIME(),
                    RecountNote = N'النظام: أعد العدّ وحدد سبب الفرق (نقص في الصرف، أو تلف/فقد) ليُرفع لمركز الاعتمادات'
                WHERE Status = N'PendingVariance';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Transfers_VarianceReason",
                schema: "inv",
                table: "Transfers",
                sql: "[VarianceReason] IN (N'ShortDispatched', N'DamagedOrLost')");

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_Status",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Transfers_VarianceReason",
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
                name: "RecountAtUtc",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "RecountNote",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "ResponsibleId",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "ResponsibleName",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "VarianceReason",
                schema: "inv",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "ResponsibleId",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "ResponsibleName",
                schema: "inv",
                table: "Movements");

            migrationBuilder.Sql("UPDATE inv.Transfers SET Status = N'PendingVariance' WHERE Status = N'Recount';");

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
