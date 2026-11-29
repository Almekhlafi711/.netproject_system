using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartRep.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_StandardCost",
                schema: "catalog",
                table: "Products",
                sql: "[StandardCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_TaxRate",
                schema: "catalog",
                table: "Products",
                sql: "[TaxRate] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PriceLists_Period",
                schema: "catalog",
                table: "PriceLists",
                sql: "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PriceListLines_Price",
                schema: "catalog",
                table: "PriceListLines",
                sql: "[Price] >= 0 AND [MinPrice] >= 0 AND [MinPrice] <= [Price]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountRules_DiscountPercent",
                schema: "catalog",
                table: "DiscountRules",
                sql: "[DiscountPercent] > 0 AND [DiscountPercent] <= 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountRules_MinQuantity",
                schema: "catalog",
                table: "DiscountRules",
                sql: "[MinQuantity] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountRules_Period",
                schema: "catalog",
                table: "DiscountRules",
                sql: "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountRules_Target",
                schema: "catalog",
                table: "DiscountRules",
                sql: "[Target] IN (N'AllProducts', N'Category', N'Product')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_StandardCost",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_TaxRate",
                schema: "catalog",
                table: "Products");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PriceLists_Period",
                schema: "catalog",
                table: "PriceLists");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PriceListLines_Price",
                schema: "catalog",
                table: "PriceListLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountRules_DiscountPercent",
                schema: "catalog",
                table: "DiscountRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountRules_MinQuantity",
                schema: "catalog",
                table: "DiscountRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountRules_Period",
                schema: "catalog",
                table: "DiscountRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountRules_Target",
                schema: "catalog",
                table: "DiscountRules");
        }
    }
}
