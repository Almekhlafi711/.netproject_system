using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_SystemPolicies_ValueType",
                schema: "gov",
                table: "SystemPolicies",
                sql: "[ValueType] IN (N'WholeNumber', N'FractionalNumber', N'Boolean', N'Text')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DocumentSequences_LastNumber",
                schema: "gov",
                table: "DocumentSequences",
                sql: "[LastNumber] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveVersions_Status",
                schema: "gov",
                table: "ArchiveVersions",
                sql: "[Status] IN (N'Open', N'Locked')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveRecords_DocumentType",
                schema: "gov",
                table: "ArchiveRecords",
                sql: "[DocumentType] IN (N'Contract', N'Invoice', N'Receipt', N'InventoryReport', N'SettlementMinutes', N'RoutePlan', N'AssetCustody', N'DeliveryNote', N'Other')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveRecords_Status",
                schema: "gov",
                table: "ArchiveRecords",
                sql: "[Status] IN (N'Open', N'Locked')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArchiveEditRequests_Status",
                schema: "gov",
                table: "ArchiveEditRequests",
                sql: "[Status] IN (N'Pending', N'Approved', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps",
                sql: "[Action] IN (N'Submitted', N'Approved', N'Rejected', N'Returned', N'Escalated', N'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Levels",
                schema: "gov",
                table: "ApprovalRequests",
                sql: "[CurrentLevel] BETWEEN 1 AND 3 AND [RequiredLevel] BETWEEN 1 AND 3");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "gov",
                table: "ApprovalRequests",
                sql: "[Status] IN (N'Pending', N'Approved', N'Rejected', N'Returned', N'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SystemPolicies_ValueType",
                schema: "gov",
                table: "SystemPolicies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DocumentSequences_LastNumber",
                schema: "gov",
                table: "DocumentSequences");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveVersions_Status",
                schema: "gov",
                table: "ArchiveVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveRecords_DocumentType",
                schema: "gov",
                table: "ArchiveRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveRecords_Status",
                schema: "gov",
                table: "ArchiveRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArchiveEditRequests_Status",
                schema: "gov",
                table: "ArchiveEditRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Levels",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Status",
                schema: "gov",
                table: "ApprovalRequests");
        }
    }
}
