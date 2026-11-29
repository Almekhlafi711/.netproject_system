using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Integration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SyncFramework : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OutboundDocuments",
                schema: "erp",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetSystem = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Path = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadSha256 = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExternalReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboundDocuments", x => x.Id);
                    table.CheckConstraint("CK_OutboundDocuments_Attempts", "[Attempts] >= 0 AND [Attempts] <= 12");
                    table.CheckConstraint("CK_OutboundDocuments_Status", "[Status] IN (N'Pending', N'Accepted', N'Rejected', N'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "SyncRecordErrors",
                schema: "erp",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Feed = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false),
                    ExternalId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SourceModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncRecordErrors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SyncRuns",
                schema: "erp",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Feed = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false),
                    SourceSystem = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    TriggeredBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SinceUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WatermarkAfterUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Pages = table.Column<int>(type: "int", nullable: false),
                    Fetched = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<int>(type: "int", nullable: false),
                    Updated = table.Column<int>(type: "int", nullable: false),
                    Deactivated = table.Column<int>(type: "int", nullable: false),
                    Unchanged = table.Column<int>(type: "int", nullable: false),
                    Failed = table.Column<int>(type: "int", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncRuns", x => x.Id);
                    table.CheckConstraint("CK_SyncRuns_Counts", "[Pages] >= 0 AND [Fetched] >= 0 AND [Created] >= 0 AND [Updated] >= 0 AND [Deactivated] >= 0 AND [Unchanged] >= 0 AND [Failed] >= 0");
                    table.CheckConstraint("CK_SyncRuns_Status", "[Status] IN (N'Running', N'Succeeded', N'CompletedWithErrors', N'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "SyncStates",
                schema: "erp",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Feed = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false),
                    SourceSystem = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    WatermarkUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LastRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastRunAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastSuccessAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ConsecutiveFailures = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncStates", x => x.Id);
                    table.CheckConstraint("CK_SyncStates_Failures", "[ConsecutiveFailures] >= 0");
                    table.CheckConstraint("CK_SyncStates_LastStatus", "[LastStatus] IN (N'Running', N'Succeeded', N'CompletedWithErrors', N'Failed')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutboundDocuments_CompanyId_Status_CreatedAtUtc",
                schema: "erp",
                table: "OutboundDocuments",
                columns: new[] { "CompanyId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboundDocuments_Due",
                schema: "erp",
                table: "OutboundDocuments",
                column: "NextAttemptAtUtc",
                filter: "[Status] = N'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_OutboundDocuments_TargetSystem_DocumentType_DocumentId",
                schema: "erp",
                table: "OutboundDocuments",
                columns: new[] { "TargetSystem", "DocumentType", "DocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncRecordErrors_CompanyId_Feed_OccurredAtUtc",
                schema: "erp",
                table: "SyncRecordErrors",
                columns: new[] { "CompanyId", "Feed", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncRecordErrors_RunId",
                schema: "erp",
                table: "SyncRecordErrors",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_SyncRuns_CompanyId_Feed_StartedAtUtc",
                schema: "erp",
                table: "SyncRuns",
                columns: new[] { "CompanyId", "Feed", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncRuns_CompanyId_StartedAtUtc",
                schema: "erp",
                table: "SyncRuns",
                columns: new[] { "CompanyId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncStates_CompanyId_Feed",
                schema: "erp",
                table: "SyncStates",
                columns: new[] { "CompanyId", "Feed" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutboundDocuments",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "SyncRecordErrors",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "SyncRuns",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "SyncStates",
                schema: "erp");
        }
    }
}
