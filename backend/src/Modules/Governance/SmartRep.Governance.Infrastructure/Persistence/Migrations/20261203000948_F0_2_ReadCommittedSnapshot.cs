using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F0.2 (القرار DB-1): تفعيل READ_COMMITTED_SNAPSHOT على القاعدة. القراءة تقرأ آخر نسخة مثبتة دون أقفال، فلا تحجب
    /// التقارير واللوحات الطويلة الترحيلَ ولا يحجبها. الكلفة: نسخ الصفوف المعدّلة في tempdb فقط.
    /// تملكها الحوكمة لأنها أول وحدة تُطبَّق الـ Migrations الخاصة بها. الأمر يحتاج صلاحية ALTER على القاعدة؛ في الإنتاج يفعّله مسؤول
    /// القاعدة مرة عند إنشائها (docs/database/README.md)، فيجده هذا الشرط مفعّلاً ولا يحتاجها حساب النشر.
    /// </summary>
    public partial class F0_2_ReadCommittedSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ALTER DATABASE لا يعمل داخل معاملة؛ وROLLBACK IMMEDIATE لأن التفعيل يحتاج أن يكون الاتصال الوحيد بالقاعدة
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_read_committed_snapshot_on = 1)
                    ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
                """,
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_read_committed_snapshot_on = 1)
                    ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE;
                """,
                suppressTransaction: true);
        }
    }
}
