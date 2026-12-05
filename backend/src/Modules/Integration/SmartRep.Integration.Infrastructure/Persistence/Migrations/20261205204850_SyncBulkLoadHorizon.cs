using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Integration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SyncBulkLoadHorizon : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BulkLoadThroughUtc",
                schema: "erp",
                table: "SyncStates",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BulkLoadThroughUtc",
                schema: "erp",
                table: "SyncStates");
        }
    }
}
