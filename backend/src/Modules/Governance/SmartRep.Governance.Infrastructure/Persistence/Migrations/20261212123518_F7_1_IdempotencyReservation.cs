using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F7_1_IdempotencyReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "StatusCode",
                schema: "gov",
                table: "IdempotentRequests",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                schema: "gov",
                table: "IdempotentRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseExpiresAtUtc",
                schema: "gov",
                table: "IdempotentRequests",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseToken",
                schema: "gov",
                table: "IdempotentRequests",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "RequestHash",
                schema: "gov",
                table: "IdempotentRequests",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "State",
                schema: "gov",
                table: "IdempotentRequests",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // الصفوف القائمة (قبل F7.1) ردود مكتملة بلا بصمة: تبقى مكتملة، وبصمتها أصفار فلا تطابق أي طلب، فإعادة مفتاح قديم
            // تُرفض «مستعمل لطلب آخر» ولا تُنفَّذ ثانية؛ والصفوف تنتهي بمدة الاحتفاظ (48 ساعة)
            migrationBuilder.Sql("""
                UPDATE [gov].[IdempotentRequests]
                SET [State] = N'Completed',
                    [RequestHash] = REPLICATE('0', 64),
                    [LeaseToken] = NEWID(),
                    [LeaseExpiresAtUtc] = [CreatedAtUtc],
                    [CompletedAtUtc] = [CreatedAtUtc];
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_IdempotentRequests_Completed",
                schema: "gov",
                table: "IdempotentRequests",
                sql: "[State] <> 'Completed' OR ([StatusCode] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_IdempotentRequests_State",
                schema: "gov",
                table: "IdempotentRequests",
                sql: "[State] IN (N'InProgress', N'Committed', N'Completed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_IdempotentRequests_Completed",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IdempotentRequests_State",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAtUtc",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropColumn(
                name: "LeaseToken",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropColumn(
                name: "RequestHash",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.DropColumn(
                name: "State",
                schema: "gov",
                table: "IdempotentRequests");

            migrationBuilder.AlterColumn<int>(
                name: "StatusCode",
                schema: "gov",
                table: "IdempotentRequests",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
