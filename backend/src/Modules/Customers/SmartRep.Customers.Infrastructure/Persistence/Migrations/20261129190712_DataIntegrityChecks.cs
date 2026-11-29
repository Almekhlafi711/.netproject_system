using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_TargetCustomers_Segment",
                schema: "crm",
                table: "TargetCustomers",
                sql: "[Segment] IN (N'Retail', N'Wholesale', N'Supermarket', N'HoReCa', N'Kiosk', N'Institution')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TargetCustomers_Status",
                schema: "crm",
                table: "TargetCustomers",
                sql: "[Status] IN (N'Pending', N'Approved', N'Rejected')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Partners_Contract",
                schema: "crm",
                table: "Partners",
                sql: "[ContractEnd] IS NULL OR [ContractEnd] >= [ContractStart]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Partners_CreditLimit",
                schema: "crm",
                table: "Partners",
                sql: "[CreditLimit] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Partners_Kind",
                schema: "crm",
                table: "Partners",
                sql: "[Kind] IN (N'Distributor', N'Agent')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Partners_PaymentTermDays",
                schema: "crm",
                table: "Partners",
                sql: "[PaymentTermDays] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Partners_TradeDiscountPercent",
                schema: "crm",
                table: "Partners",
                sql: "[TradeDiscountPercent] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PartnerIncentiveTiers_Tier",
                schema: "crm",
                table: "PartnerIncentiveTiers",
                sql: "[MinQuantity] > 0 AND [BonusPercent] > 0 AND [BonusPercent] <= 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Coordinates",
                schema: "crm",
                table: "Customers",
                sql: "([Latitude] IS NULL OR [Latitude] BETWEEN -90 AND 90) AND ([Longitude] IS NULL OR [Longitude] BETWEEN -180 AND 180)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_CreditLimit",
                schema: "crm",
                table: "Customers",
                sql: "[CreditLimit] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_GeofenceMeters",
                schema: "crm",
                table: "Customers",
                sql: "[GeofenceMeters] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_PaymentTermDays",
                schema: "crm",
                table: "Customers",
                sql: "[PaymentTermDays] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Segment",
                schema: "crm",
                table: "Customers",
                sql: "[Segment] IN (N'Retail', N'Wholesale', N'Supermarket', N'HoReCa', N'Kiosk', N'Institution')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Status",
                schema: "crm",
                table: "Customers",
                sql: "[Status] IN (N'Active', N'Suspended')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerAssignments_DebtResponsibility",
                schema: "crm",
                table: "CustomerAssignments",
                sql: "[DebtResponsibility] IN (N'PreviousRep', N'NewRep')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerAssignments_Period",
                schema: "crm",
                table: "CustomerAssignments",
                sql: "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TargetCustomers_Segment",
                schema: "crm",
                table: "TargetCustomers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TargetCustomers_Status",
                schema: "crm",
                table: "TargetCustomers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Partners_Contract",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Partners_CreditLimit",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Partners_Kind",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Partners_PaymentTermDays",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Partners_TradeDiscountPercent",
                schema: "crm",
                table: "Partners");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PartnerIncentiveTiers_Tier",
                schema: "crm",
                table: "PartnerIncentiveTiers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Coordinates",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_CreditLimit",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_GeofenceMeters",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_PaymentTermDays",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Segment",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Status",
                schema: "crm",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerAssignments_DebtResponsibility",
                schema: "crm",
                table: "CustomerAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerAssignments_Period",
                schema: "crm",
                table: "CustomerAssignments");
        }
    }
}
