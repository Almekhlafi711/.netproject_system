using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Governance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F5_5_ApprovalParties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApprovalRequestParties",
                schema: "gov",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalRequestParties", x => new { x.RequestId, x.UserId });
                    table.ForeignKey(
                        name: "FK_ApprovalRequestParties_ApprovalRequests_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "gov",
                        principalTable: "ApprovalRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequestParties_UserId",
                schema: "gov",
                table: "ApprovalRequestParties",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApprovalRequestParties",
                schema: "gov");
        }
    }
}
