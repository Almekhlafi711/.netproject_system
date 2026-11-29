using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Profitability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditAgingAndLossTurn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DaysToLoss",
                schema: "profit",
                table: "Forecasts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Pattern",
                schema: "profit",
                table: "Forecasts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CreditAccruals",
                schema: "profit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AccruedThrough = table.Column<DateOnly>(type: "date", nullable: false),
                    Accrued = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditAccruals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreditAccruals_DocumentId",
                schema: "profit",
                table: "CreditAccruals",
                column: "DocumentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreditAccruals",
                schema: "profit");

            migrationBuilder.DropColumn(
                name: "DaysToLoss",
                schema: "profit",
                table: "Forecasts");

            migrationBuilder.DropColumn(
                name: "Pattern",
                schema: "profit",
                table: "Forecasts");
        }
    }
}
