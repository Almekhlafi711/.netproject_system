using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ErpBranches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "org",
                table: "Companies",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceModifiedAtUtc",
                schema: "org",
                table: "Companies",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceSystem",
                schema: "org",
                table: "Companies",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedAtUtc",
                schema: "org",
                table: "Companies",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CostCenterCode",
                schema: "org",
                table: "Branches",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "org",
                table: "Branches",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceModifiedAtUtc",
                schema: "org",
                table: "Branches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceSystem",
                schema: "org",
                table: "Branches",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedAtUtc",
                schema: "org",
                table: "Branches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Territories_Code",
                schema: "org",
                table: "Territories",
                sql: "LEN([Code]) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Teams_Code",
                schema: "org",
                table: "Teams",
                sql: "LEN([Code]) > 0");

            migrationBuilder.CreateIndex(
                name: "UX_Companies_External",
                schema: "org",
                table: "Companies",
                columns: new[] { "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Companies_Code",
                schema: "org",
                table: "Companies",
                sql: "LEN([Code]) > 0");

            migrationBuilder.CreateIndex(
                name: "UX_Branches_External",
                schema: "org",
                table: "Branches",
                columns: new[] { "CompanyId", "SourceSystem", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Branches_Code",
                schema: "org",
                table: "Branches",
                sql: "LEN([Code]) > 0 AND [Code] NOT LIKE N'%[^A-Za-z0-9-]%'");

            // G6: سياسة أمن الصفوف نفسها بقيود كتابة كذلك (لا يُكتب صف خارج نطاق المستخدم حتى لو أخطأ التطبيق)
            migrationBuilder.Sql(RowLevelSecuritySql.DropPolicy);
            migrationBuilder.Sql(RowLevelSecuritySql.CreatePolicyWithBlock);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RowLevelSecuritySql.DropPolicy);
            migrationBuilder.Sql(RowLevelSecuritySql.CreatePolicy);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Territories_Code",
                schema: "org",
                table: "Territories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Teams_Code",
                schema: "org",
                table: "Teams");

            migrationBuilder.DropIndex(
                name: "UX_Companies_External",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Companies_Code",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropIndex(
                name: "UX_Branches_External",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Branches_Code",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "SourceModifiedAtUtc",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "SourceSystem",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "SyncedAtUtc",
                schema: "org",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "CostCenterCode",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "SourceModifiedAtUtc",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "SourceSystem",
                schema: "org",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "SyncedAtUtc",
                schema: "org",
                table: "Branches");
        }
    }
}
