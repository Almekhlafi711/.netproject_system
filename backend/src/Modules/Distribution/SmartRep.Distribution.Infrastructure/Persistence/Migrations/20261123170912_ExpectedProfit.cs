using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Distribution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpectedProfit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedNetProfit",
                schema: "dist",
                table: "Orders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExpectedNetProfit",
                schema: "dist",
                table: "Orders");
        }
    }
}
