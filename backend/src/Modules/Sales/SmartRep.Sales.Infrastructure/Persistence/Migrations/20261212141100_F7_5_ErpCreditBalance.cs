using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F7_5_ErpCreditBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreditBalanceAsOfUtc",
                schema: "sales",
                table: "Invoices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditSource",
                schema: "sales",
                table: "Invoices",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");

            // الفواتير السابقة: الآجل قيس على الذمة المحلية، والنقدي لا قياس له
            migrationBuilder.Sql("UPDATE [sales].[Invoices] SET [CreditSource] = N'Local' WHERE [PaymentType] = N'Credit'");

            migrationBuilder.AddColumn<DateTime>(
                name: "ErpPostedAtUtc",
                schema: "sales",
                table: "Invoices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerErpBalances",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    AsOfUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PulledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerErpBalances", x => x.Id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_CreditSource",
                schema: "sales",
                table: "Invoices",
                sql: "[CreditSource] IN (N'None', N'Live', N'Cached', N'Local')");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerErpBalances_CompanyId",
                schema: "sales",
                table: "CustomerErpBalances",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerErpBalances_CustomerId",
                schema: "sales",
                table: "CustomerErpBalances",
                column: "CustomerId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerErpBalances",
                schema: "sales");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_CreditSource",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CreditBalanceAsOfUtc",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CreditSource",
                schema: "sales",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ErpPostedAtUtc",
                schema: "sales",
                table: "Invoices");
        }
    }
}
