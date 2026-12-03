using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SignInEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SignInEvents",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    DeviceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Platform = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignInEvents", x => x.Id);
                    table.CheckConstraint("CK_SignInEvents_AccountMatchesOutcome", "([Outcome] = N'UnknownUser' AND [UserId] IS NULL AND [CompanyId] IS NULL) OR ([Outcome] <> N'UnknownUser' AND [UserId] IS NOT NULL)");
                    table.CheckConstraint("CK_SignInEvents_Outcome", "[Outcome] IN (N'Succeeded', N'InvalidPassword', N'UnknownUser', N'LockedOut', N'AccountDisabled', N'DeviceBlocked', N'DevicePendingApproval')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SignInEvents_CreatedAtUtc",
                schema: "identity",
                table: "SignInEvents",
                column: "CreatedAtUtc")
                .Annotation("SqlServer:Include", new[] { "CompanyId", "Outcome" });

            migrationBuilder.CreateIndex(
                name: "IX_SignInEvents_UserId_CreatedAtUtc",
                schema: "identity",
                table: "SignInEvents",
                columns: new[] { "UserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SignInEvents",
                schema: "identity");
        }
    }
}
