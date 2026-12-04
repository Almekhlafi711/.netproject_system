using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F2_12_ApprovalBoxIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ApprovalRequests_CompanyId_Status_DueAtUtc",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_CompanyId_DecidedAtUtc",
                schema: "gov",
                table: "ApprovalRequests",
                columns: new[] { "CompanyId", "DecidedAtUtc" })
                .Annotation("SqlServer:Include", new[] { "Status", "Type", "BranchId", "TeamId", "RequestedById", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_CompanyId_Status_DueAtUtc",
                schema: "gov",
                table: "ApprovalRequests",
                columns: new[] { "CompanyId", "Status", "DueAtUtc" })
                .Annotation("SqlServer:Include", new[] { "Type", "BranchId", "TeamId", "RequestedById", "CurrentLevel", "EscalationCount", "IsDeleted" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ApprovalRequests_CompanyId_DecidedAtUtc",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalRequests_CompanyId_Status_DueAtUtc",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_CompanyId_Status_DueAtUtc",
                schema: "gov",
                table: "ApprovalRequests",
                columns: new[] { "CompanyId", "Status", "DueAtUtc" });
        }
    }
}
