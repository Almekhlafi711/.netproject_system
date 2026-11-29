using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Profitability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Recommendations_Action",
                schema: "profit",
                table: "Recommendations",
                sql: "[Action] IN (N'RouteAdjustment', N'StrategicQuota', N'CreditFreeze', N'TermsReview')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Recommendations_Cause",
                schema: "profit",
                table: "Recommendations",
                sql: "[Cause] IN (N'None', N'Volume', N'Mix', N'RouteCost', N'Credit', N'Returns')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Recommendations_Status",
                schema: "profit",
                table: "Recommendations",
                sql: "[Status] IN (N'Proposed', N'Submitted', N'Applied', N'Dismissed', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProfitEntries_Component",
                schema: "profit",
                table: "ProfitEntries",
                sql: "[Component] IN (N'GrossSales', N'Discount', N'ReturnedSales', N'Cogs', N'ReturnedCogs', N'Fuel', N'Depreciation', N'TimeCost', N'CreditCost', N'FixedCost', N'StructuralShare', N'Commission', N'FieldEstimate', N'TradeDiscount', N'Incentive', N'Transport', N'Promotion', N'ManagementShare', N'RegionSupport')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProfitEntries_Source",
                schema: "profit",
                table: "ProfitEntries",
                sql: "[Source] IN (N'Invoice', N'Return', N'Visit', N'Trip', N'PartnerOrder', N'PartnerReturn', N'Shipment', N'Promotion', N'Collection', N'CreditNote')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Forecasts_PrimaryCause",
                schema: "profit",
                table: "Forecasts",
                sql: "[PrimaryCause] IN (N'None', N'Volume', N'Mix', N'RouteCost', N'Credit', N'Returns')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Forecasts_Status",
                schema: "profit",
                table: "Forecasts",
                sql: "[Status] IN (N'AtRisk', N'Declining', N'Stable', N'Improving', N'InsufficientData')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CostParameters_Period",
                schema: "profit",
                table: "CostParameters",
                sql: "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Recommendations_Action",
                schema: "profit",
                table: "Recommendations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Recommendations_Cause",
                schema: "profit",
                table: "Recommendations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Recommendations_Status",
                schema: "profit",
                table: "Recommendations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProfitEntries_Component",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProfitEntries_Source",
                schema: "profit",
                table: "ProfitEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Forecasts_PrimaryCause",
                schema: "profit",
                table: "Forecasts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Forecasts_Status",
                schema: "profit",
                table: "Forecasts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CostParameters_Period",
                schema: "profit",
                table: "CostParameters");
        }
    }
}
