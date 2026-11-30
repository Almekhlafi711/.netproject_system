using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PermissionGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KnownPermissions",
                schema: "identity");

            migrationBuilder.CreateTable(
                name: "PermissionGrants",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Permission = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    GrantedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    RevokeReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PermissionGrants", x => x.Id);
                    table.CheckConstraint("CK_PermissionGrants_Ended", "([Status] = N'Active' AND [EndedAtUtc] IS NULL) OR ([Status] <> N'Active' AND [EndedAtUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_PermissionGrants_Expiry", "[ExpiresAtUtc] IS NULL OR [ExpiresAtUtc] > [GrantedAtUtc]");
                    table.CheckConstraint("CK_PermissionGrants_Reason", "LEN([Reason]) >= 5");
                    table.CheckConstraint("CK_PermissionGrants_Revocation", "([Status] = N'Revoked' AND [RevokedById] IS NOT NULL AND [RevokedByName] IS NOT NULL AND [RevokeReason] IS NOT NULL) OR ([Status] <> N'Revoked' AND [RevokedById] IS NULL AND [RevokedByName] IS NULL AND [RevokeReason] IS NULL)");
                    table.CheckConstraint("CK_PermissionGrants_Status", "[Status] IN (N'Active', N'Revoked', N'Expired')");
                    table.ForeignKey(
                        name: "FK_PermissionGrants_Users_GrantedById",
                        column: x => x.GrantedById,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PermissionGrants_Users_RevokedById",
                        column: x => x.RevokedById,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PermissionGrants_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGrants_CompanyId_GrantedAtUtc",
                schema: "identity",
                table: "PermissionGrants",
                columns: new[] { "CompanyId", "GrantedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGrants_Expiring",
                schema: "identity",
                table: "PermissionGrants",
                column: "ExpiresAtUtc",
                filter: "[Status] = N'Active' AND [ExpiresAtUtc] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGrants_GrantedById",
                schema: "identity",
                table: "PermissionGrants",
                column: "GrantedById");

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGrants_RevokedById",
                schema: "identity",
                table: "PermissionGrants",
                column: "RevokedById");

            migrationBuilder.CreateIndex(
                name: "UX_PermissionGrants_Active",
                schema: "identity",
                table: "PermissionGrants",
                columns: new[] { "UserId", "Permission" },
                unique: true,
                filter: "[Status] = N'Active'")
                .Annotation("SqlServer:Include", new[] { "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PermissionGrants",
                schema: "identity");

            migrationBuilder.CreateTable(
                name: "KnownPermissions",
                schema: "identity",
                columns: table => new
                {
                    Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    AddedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KnownPermissions", x => x.Code);
                });
        }
    }
}
