using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Planning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_TargetLines_Targets",
                schema: "planning",
                table: "TargetLines",
                sql: "[Amount] >= 0 AND [Quantity] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesTargets_Status",
                schema: "planning",
                table: "SalesTargets",
                sql: "[Status] IN (N'Draft', N'Approved')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesTargets_Targets",
                schema: "planning",
                table: "SalesTargets",
                sql: "[AmountTarget] >= 0 AND [QuantityTarget] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoutePlanStops_Purpose",
                schema: "planning",
                table: "RoutePlanStops",
                sql: "[Purpose] IN (N'Sales', N'Collection', N'Survey', N'Merchandising')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoutePlans_Period",
                schema: "planning",
                table: "RoutePlans",
                sql: "[EndDate] >= [StartDate]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoutePlans_Status",
                schema: "planning",
                table: "RoutePlans",
                sql: "[Status] IN (N'Draft', N'PendingApproval', N'Published', N'Returned')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TargetLines_Targets",
                schema: "planning",
                table: "TargetLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesTargets_Status",
                schema: "planning",
                table: "SalesTargets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesTargets_Targets",
                schema: "planning",
                table: "SalesTargets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoutePlanStops_Purpose",
                schema: "planning",
                table: "RoutePlanStops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoutePlans_Period",
                schema: "planning",
                table: "RoutePlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoutePlans_Status",
                schema: "planning",
                table: "RoutePlans");
        }
    }
}
