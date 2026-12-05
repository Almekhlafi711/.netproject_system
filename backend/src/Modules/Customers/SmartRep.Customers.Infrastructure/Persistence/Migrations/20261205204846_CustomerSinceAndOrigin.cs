using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerSinceAndOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "CustomerSince",
                schema: "crm",
                table: "Customers",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                schema: "crm",
                table: "Customers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // F3.14: من أين جاء كل عميل قائم، ومتى بدأ التعامل معه. المربوط بالـ ERP ولم يأتِ من مستهدف وصل في التحميل الأول، ولا
            // تاريخ موثوق له في الـ ERP بعد: بدء تعامله غير معروف فلا يُعدّ جديداً، ولا يُؤخذ من تاريخ وصوله. والباقي فُتح في
            // المنصة: بدأ التعامل يوم إنشائه فيها
            migrationBuilder.Sql(
                """
                UPDATE crm.Customers
                SET Origin = CASE WHEN ExternalId IS NOT NULL AND SourceProspectId IS NULL THEN N'BulkLoad' ELSE N'Platform' END,
                    CustomerSince = CASE WHEN ExternalId IS NOT NULL AND SourceProspectId IS NULL THEN NULL ELSE CAST(CreatedAtUtc AS date) END;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Origin",
                schema: "crm",
                table: "Customers",
                sql: "[Origin] IN (N'Platform', N'ErpIncremental', N'BulkLoad')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Origin",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CustomerSince",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Origin",
                schema: "crm",
                table: "Customers");
        }
    }
}
