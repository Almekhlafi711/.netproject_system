using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Field.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Visits_Outcome",
                schema: "field",
                table: "Visits",
                sql: "[Outcome] IN (N'Sale', N'Collection', N'NoOrder', N'ShopClosed', N'Other')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Visits_Status",
                schema: "field",
                table: "Visits",
                sql: "[Status] IN (N'Open', N'Completed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Trips_Status",
                schema: "field",
                table: "Trips",
                sql: "[Status] IN (N'Open', N'Closed', N'ClosingPending')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GpsPoints_Coordinates",
                schema: "field",
                table: "GpsPoints",
                sql: "[Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Expenses_Amount",
                schema: "field",
                table: "Expenses",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Expenses_Category",
                schema: "field",
                table: "Expenses",
                sql: "[Category] IN (N'Fuel', N'Meals', N'Maintenance', N'Parking', N'Loading', N'Communication', N'Other')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Expenses_Status",
                schema: "field",
                table: "Expenses",
                sql: "[Status] IN (N'Approved', N'PendingApproval', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosings_ActualCash",
                schema: "field",
                table: "DailyClosings",
                sql: "[ActualCash] >= 0 AND [Tolerance] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosings_Status",
                schema: "field",
                table: "DailyClosings",
                sql: "[Status] IN (N'Closed', N'PendingApproval', N'Returned')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Custodies_Kind",
                schema: "field",
                table: "Custodies",
                sql: "[Kind] IN (N'Cash', N'Asset')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Custodies_Status",
                schema: "field",
                table: "Custodies",
                sql: "[Status] IN (N'PendingApproval', N'Approved', N'Delivered', N'Settled', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Alerts_Severity",
                schema: "field",
                table: "Alerts",
                sql: "[Severity] IN (N'Info', N'Warning', N'Critical')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Alerts_Type",
                schema: "field",
                table: "Alerts",
                sql: "[Type] IN (N'OutsideGeofence', N'MockLocation', N'LateVisit', N'RouteDeviation', N'ImplausibleSpeed', N'UnplannedVisit')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Visits_Outcome",
                schema: "field",
                table: "Visits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Visits_Status",
                schema: "field",
                table: "Visits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Trips_Status",
                schema: "field",
                table: "Trips");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GpsPoints_Coordinates",
                schema: "field",
                table: "GpsPoints");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Expenses_Amount",
                schema: "field",
                table: "Expenses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Expenses_Category",
                schema: "field",
                table: "Expenses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Expenses_Status",
                schema: "field",
                table: "Expenses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosings_ActualCash",
                schema: "field",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosings_Status",
                schema: "field",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Custodies_Kind",
                schema: "field",
                table: "Custodies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Custodies_Status",
                schema: "field",
                table: "Custodies");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Alerts_Severity",
                schema: "field",
                table: "Alerts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Alerts_Type",
                schema: "field",
                table: "Alerts");
        }
    }
}
