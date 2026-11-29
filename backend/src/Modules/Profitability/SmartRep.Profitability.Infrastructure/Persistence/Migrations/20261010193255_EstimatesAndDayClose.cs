using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Profitability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EstimatesAndDayClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsEstimate",
                schema: "profit",
                table: "ProfitEntries",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // القيود المحتسبة قبل إضافة العلامة: تقدير لحظة البيع وعكسه تقديريان بطبيعتهما
            migrationBuilder.Sql("UPDATE [profit].[ProfitEntries] SET [IsEstimate] = 1 WHERE [Component] = 'FieldEstimate';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsEstimate",
                schema: "profit",
                table: "ProfitEntries");
        }
    }
}
