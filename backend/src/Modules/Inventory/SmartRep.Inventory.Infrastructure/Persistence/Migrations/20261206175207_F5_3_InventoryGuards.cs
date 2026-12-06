using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F5_3_InventoryGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Movements_Quantity",
                schema: "inv",
                table: "Movements",
                sql: "[Quantity] <> 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Balances_Quantity",
                schema: "inv",
                table: "Balances",
                sql: "[Quantity] >= 0");

            // BR-09: الحركة سجل للإضافة فقط. المشغّل يرفض أي تعديل أو حذف لها على كل الحسابات (المدير منها)، والتصحيح حركة
            // تسوية جديدة. ويمنعه سكربت الصلاحيات أيضاً عن حساب التطبيق (scripts/database/security-least-privilege.sql).
            migrationBuilder.Sql("""
                CREATE TRIGGER inv.TR_Movements_AppendOnly ON inv.Movements
                INSTEAD OF UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    THROW 51009, N'inv.Movements: حركة المخزون لا تُعدَّل ولا تُحذف؛ التصحيح حركة تسوية جديدة (BR-09).', 1;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER inv.TR_Movements_AppendOnly;");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Movements_Quantity",
                schema: "inv",
                table: "Movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Balances_Quantity",
                schema: "inv",
                table: "Balances");
        }
    }
}
