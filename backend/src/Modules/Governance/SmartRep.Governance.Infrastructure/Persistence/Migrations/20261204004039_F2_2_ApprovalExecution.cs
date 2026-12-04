using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F2_2_ApprovalExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExecutedAtUtc",
                schema: "gov",
                table: "ApprovalRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Execution",
                schema: "gov",
                table: "ApprovalRequests",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "ExecutionError",
                schema: "gov",
                table: "ApprovalRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            // ما حُسم قبل F2.2 نُفِّذ أثره قبل حفظ قراره (المحرك القديم لا يحفظ قراراً تعذّر أثره)
            migrationBuilder.Sql(
                "UPDATE gov.ApprovalRequests SET Execution = N'Executed', ExecutedAtUtc = DecidedAtUtc WHERE Status IN (N'Approved', N'Rejected', N'Returned');");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps",
                sql: "[Action] IN (N'Submitted', N'Approved', N'Rejected', N'Returned', N'Escalated', N'Cancelled', N'Executed', N'ExecutionFailed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_Execution",
                schema: "gov",
                table: "ApprovalRequests",
                sql: "[Execution] IN (N'None', N'Pending', N'Executed', N'Failed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_ExecutionErrorWhenFailed",
                schema: "gov",
                table: "ApprovalRequests",
                sql: "([Execution] = N'Failed' AND [ExecutionError] IS NOT NULL) OR ([Execution] <> N'Failed' AND [ExecutionError] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalRequests_ExecutionFollowsDecision",
                schema: "gov",
                table: "ApprovalRequests",
                sql: "([Execution] = N'None' AND [Status] IN (N'Pending', N'Cancelled')) OR ([Execution] <> N'None' AND [Status] IN (N'Approved', N'Rejected', N'Returned'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_Execution",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_ExecutionErrorWhenFailed",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovalRequests_ExecutionFollowsDecision",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "ExecutedAtUtc",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "Execution",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "ExecutionError",
                schema: "gov",
                table: "ApprovalRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovalSteps_Action",
                schema: "gov",
                table: "ApprovalSteps",
                sql: "[Action] IN (N'Submitted', N'Approved', N'Rejected', N'Returned', N'Escalated', N'Cancelled')");
        }
    }
}
