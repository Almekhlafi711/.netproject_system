using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_PerformanceNotes_Kind",
                schema: "notify",
                table: "PerformanceNotes",
                sql: "[Kind] IN (N'Praise', N'Coaching', N'Warning')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PerformanceNotes_Topic",
                schema: "notify",
                table: "PerformanceNotes",
                sql: "[Topic] IN (N'Sales', N'Mix', N'Collection', N'Visits', N'Discipline', N'Profitability', N'Other')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Messages_Priority",
                schema: "notify",
                table: "Messages",
                sql: "[Priority] IN (N'Normal', N'High', N'Urgent')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversations_Audience",
                schema: "notify",
                table: "Conversations",
                sql: "[Audience] IN (N'Team', N'Branch', N'Company', N'Selected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversations_Type",
                schema: "notify",
                table: "Conversations",
                sql: "[Type] IN (N'Direct', N'Broadcast')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PerformanceNotes_Kind",
                schema: "notify",
                table: "PerformanceNotes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PerformanceNotes_Topic",
                schema: "notify",
                table: "PerformanceNotes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Messages_Priority",
                schema: "notify",
                table: "Messages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversations_Audience",
                schema: "notify",
                table: "Conversations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversations_Type",
                schema: "notify",
                table: "Conversations");
        }
    }
}
