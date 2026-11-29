using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArchiveRecords",
                schema: "gov",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CurrentVersion = table.Column<int>(type: "int", nullable: false),
                    LastReason = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ArchiveAttachments",
                schema: "gov",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UploadedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AddedInVersion = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchiveAttachments_ArchiveRecords_RecordId",
                        column: x => x.RecordId,
                        principalSchema: "gov",
                        principalTable: "ArchiveRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArchiveEditRequests",
                schema: "gov",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ProposedChange = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ProposedTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveEditRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchiveEditRequests_ArchiveRecords_RecordId",
                        column: x => x.RecordId,
                        principalSchema: "gov",
                        principalTable: "ArchiveRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // نسخ الأرشيف جدول Ledger للإضافة فقط: لا يمكن تعديل أي نسخة سابقة أو حذفها
            // حتى من مدير قاعدة البيانات، وأي عبث مباشر بالملفات يُكشف بالتحقق من سلسلة التجزئة.
            migrationBuilder.Sql("""
                CREATE TABLE gov.ArchiveVersions
                (
                    Id         uniqueidentifier NOT NULL CONSTRAINT PK_ArchiveVersions PRIMARY KEY,
                    RecordId   uniqueidentifier NOT NULL
                        CONSTRAINT FK_ArchiveVersions_ArchiveRecords_RecordId REFERENCES gov.ArchiveRecords (Id),
                    Version    int              NOT NULL,
                    Title      nvarchar(200)    NOT NULL,
                    Status     nvarchar(20)     NOT NULL,
                    Reason     nvarchar(1500)   NOT NULL,
                    ByUserId   uniqueidentifier NOT NULL,
                    ByName     nvarchar(150)    NOT NULL,
                    AtUtc      datetime2        NOT NULL,
                    IsOverride bit              NOT NULL
                )
                WITH (LEDGER = ON (APPEND_ONLY = ON));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveAttachments_RecordId",
                schema: "gov",
                table: "ArchiveAttachments",
                column: "RecordId");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveEditRequests_RecordId_Status",
                schema: "gov",
                table: "ArchiveEditRequests",
                columns: new[] { "RecordId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRecords_CompanyId_BranchId_Status",
                schema: "gov",
                table: "ArchiveRecords",
                columns: new[] { "CompanyId", "BranchId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveRecords_ReferenceNumber",
                schema: "gov",
                table: "ArchiveRecords",
                column: "ReferenceNumber");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveVersions_RecordId_Version",
                schema: "gov",
                table: "ArchiveVersions",
                columns: new[] { "RecordId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArchiveAttachments",
                schema: "gov");

            migrationBuilder.DropTable(
                name: "ArchiveEditRequests",
                schema: "gov");

            migrationBuilder.DropTable(
                name: "ArchiveVersions",
                schema: "gov");

            migrationBuilder.DropTable(
                name: "ArchiveRecords",
                schema: "gov");
        }
    }
}
