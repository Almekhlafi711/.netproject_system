using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Profitability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Channels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProfitEntries_CompanyId_Date",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.AlterColumn<string>(
                name: "Source",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(10)",
                oldMaxLength: 10);

            migrationBuilder.AlterColumn<string>(
                name: "RepName",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<Guid>(
                name: "RepId",
                schema: "profit",
                table: "ProfitEntries",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Direct");

            migrationBuilder.AddColumn<Guid>(
                name: "PartnerId",
                schema: "profit",
                table: "ProfitEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartnerName",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "RepId",
                schema: "profit",
                table: "ProfitAlerts",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.CreateIndex(
                name: "IX_ProfitEntries_CompanyId_Date",
                schema: "profit",
                table: "ProfitEntries",
                columns: new[] { "CompanyId", "Date" })
                .Annotation("SqlServer:Include", new[] { "Component", "Amount", "RepId", "CustomerId", "ProductId", "Channel", "PartnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProfitEntries_PartnerId_Date",
                schema: "profit",
                table: "ProfitEntries",
                columns: new[] { "PartnerId", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProfitEntries_CompanyId_Date",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropIndex(
                name: "IX_ProfitEntries_PartnerId_Date",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropColumn(
                name: "Channel",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropColumn(
                name: "PartnerId",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropColumn(
                name: "PartnerName",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.AlterColumn<string>(
                name: "Source",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "RepName",
                schema: "profit",
                table: "ProfitEntries",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "RepId",
                schema: "profit",
                table: "ProfitEntries",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "RepId",
                schema: "profit",
                table: "ProfitAlerts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfitEntries_CompanyId_Date",
                schema: "profit",
                table: "ProfitEntries",
                columns: new[] { "CompanyId", "Date" })
                .Annotation("SqlServer:Include", new[] { "Component", "Amount", "RepId", "CustomerId", "ProductId" });
        }
    }
}
