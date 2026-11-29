using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Integration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_ExportBatches_Status",
                schema: "erp",
                table: "ExportBatches",
                sql: "[Status] IN (N'Pending', N'Posted', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApiClients_Status",
                schema: "erp",
                table: "ApiClients",
                sql: "[Status] IN (N'Active', N'Revoked')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExportBatches_Status",
                schema: "erp",
                table: "ExportBatches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApiClients_Status",
                schema: "erp",
                table: "ApiClients");
        }
    }
}
