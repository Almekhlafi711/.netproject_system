using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogRoot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // F3.12: جذر ما تغيّر في سطر التدقيق. جدول Ledger للإضافة فقط يقبل أعمدة جديدة تقبل الفراغ، وتبقى سطوره السابقة
            // كما كُتبت (بلا جذر) وسلسلة تجزئتها سليمة
            migrationBuilder.AddColumn<string>(
                name: "RootEntityId",
                schema: "gov",
                table: "AuditLogs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RootEntityType",
                schema: "gov",
                table: "AuditLogs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_RootEntityType_RootEntityId",
                schema: "gov",
                table: "AuditLogs",
                columns: new[] { "RootEntityType", "RootEntityId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_RootEntityType_RootEntityId",
                schema: "gov",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "RootEntityId",
                schema: "gov",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "RootEntityType",
                schema: "gov",
                table: "AuditLogs");
        }
    }
}
