using SmartRep.Catalog.Domain.Categories;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Domain.Products;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.UnitTests.Catalog;

/// <summary>
/// الفئات والأصناف وقوائم الأسعار نسخ قراءة من الـ ERP (ADR-0009)، والحد الأدنى للسعر وحده محلي (D3.1، BR-05).
/// </summary>
public sealed class CatalogReplicaTests
{
    private const string Inventory = "inventory";
    private const string Sales = "sales";
    private static readonly DateTime T0 = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid Water = Guid.NewGuid();
    private static readonly Guid Milk = Guid.NewGuid();

    private static ProductSourceData ProductData(string code = " bev-001 ", string name = " مياه ", decimal cost = 1650, bool active = true, int pack = 12) =>
        new(code, name, " ", " water ", "مياه وعصائر", null, "كرتون", pack, cost, T0, 0, active);

    private static PriceListSourceData List(bool isDefault = true, params SourcePrice[] prices) =>
        new(" whl ", "جملة", "yer", new DateOnly(2026, 1, 1), null, isDefault, true, prices);

    private static PriceList NewList(params SourcePrice[] prices) =>
        PriceList.FromSource(CompanyId, "1", Sales, List(true, prices), T0, T0).Value;

    [Fact]
    public void Product_FromSource_NormalizesAndLinks_AndOlderVersionsAreIgnored()
    {
        var product = Product.FromSource(CompanyId, "1001", Inventory, ProductData(), T0, T0).Value;

        (product.Code, product.Name, product.Barcode, product.CategoryCode, product.Category).ShouldBe(("BEV-001", "مياه", null, "WATER", "مياه وعصائر"));
        (product.ExternalId, product.SourceSystem, product.StandardCost, product.IsActive).ShouldBe(("1001", Inventory, 1650m, true));

        product.ApplyFromSource("1001", Inventory, ProductData(cost: 1700), T0, T0.AddHours(1)).Value.ShouldBe(SourceChange.Unchanged);
        product.ApplyFromSource("1001", Inventory, ProductData(cost: 1700), T0.AddMinutes(-1), T0.AddHours(1)).Value.ShouldBe(SourceChange.Unchanged);
        product.StandardCost.ShouldBe(1650);

        product.ApplyFromSource("1001", Inventory, ProductData(cost: 1700), T0.AddMinutes(1), T0.AddHours(1)).Value.ShouldBe(SourceChange.Updated);
        product.ApplyFromSource("1001", Inventory, ProductData(active: false), T0.AddMinutes(2), T0.AddHours(1)).Value.ShouldBe(SourceChange.Deactivated);
        product.ApplyFromSource("1001", Inventory, ProductData(), T0.AddMinutes(3), T0.AddHours(1)).Value.ShouldBe(SourceChange.Reactivated);
    }

    [Theory]
    [InlineData("صنف-1", 1650, 12)]
    [InlineData("BEV 001", 1650, 12)]
    [InlineData("BEV-001", -1, 12)]
    [InlineData("BEV-001", 1650, 0)]
    public void Product_InvalidSourceData_IsRejected(string code, decimal cost, int pack) =>
        Product.FromSource(CompanyId, "1001", Inventory, ProductData(code: code, cost: cost, pack: pack), T0, T0)
            .IsFailure.ShouldBeTrue();

    [Fact]
    public void Product_LinkedToAnotherErpRecord_IsNotOverwritten()
    {
        var product = Product.FromSource(CompanyId, "1001", Inventory, ProductData(), T0, T0).Value;

        product.ApplyFromSource("1002", Inventory, ProductData(), T0.AddMinutes(1), T0).Error.Code.ShouldBe("Catalog.LinkedElsewhere");
        product.ApplyFromSource("1001", "accounting", ProductData(), T0.AddMinutes(1), T0).Error.Code.ShouldBe("Catalog.LinkedElsewhere");
    }

    [Fact]
    public void Category_FromSource_AndRenameIsAnUpdate()
    {
        var category = ProductCategory.FromSource(CompanyId, "3", Inventory, new(" dairy ", " ألبان ", true), T0, T0).Value;
        (category.Code, category.Name).ShouldBe(("DAIRY", "ألبان"));

        category.ApplyFromSource("3", Inventory, new("DAIRY", "ألبان وأجبان", true), T0.AddMinutes(1), T0).Value.ShouldBe(SourceChange.Updated);
        category.Name.ShouldBe("ألبان وأجبان");
        ProductCategory.FromSource(CompanyId, "3", Inventory, new("DAIRY", " ", true), T0, T0).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void DiscountRuleOnACategory_FollowsItsRename()
    {
        var rule = DiscountRule.Create(CompanyId, "ألبان 5%", DiscountTarget.Category, "ألبان", null, 10, 5, new DateOnly(2026, 1, 1), null).Value;
        var other = DiscountRule.Create(CompanyId, "مياه", DiscountTarget.Category, "مياه", null, 10, 5, new DateOnly(2026, 1, 1), null).Value;

        rule.FollowCategoryRename("ألبان", "ألبان وأجبان");
        other.FollowCategoryRename("ألبان", "ألبان وأجبان");

        (rule.Category, other.Category).ShouldBe(("ألبان وأجبان", "مياه"));
    }

    [Fact]
    public void NewPrice_StartsWithItsMinimumAtThePrice_D3_1()
    {
        var list = NewList(new SourcePrice(Water, "BEV-001", 1500));

        (list.Code, list.Currency, list.IsDefault).ShouldBe(("WHL", "YER", true));
        var line = list.Lines.Single();
        (line.Price, line.MinPrice).ShouldBe((1500m, 1500m));
        list.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void LocalMinimum_IsKeptWhileThePriceStaysAboveIt_AndFollowsAPriceBelowIt_WithAnAlertEvent_D3_1()
    {
        var list = NewList(new SourcePrice(Water, "BEV-001", 1500), new SourcePrice(Milk, "DRY-001", 800));
        list.SetMinPrices([new MinPriceInput(Water, 1400), new MinPriceInput(Milk, 750)]).IsSuccess.ShouldBeTrue();
        var waterLine = list.Lines.Single(l => l.ProductId == Water).Id;

        list.ApplyFromSource("1", Sales, List(true, new SourcePrice(Water, "BEV-001", 1550), new SourcePrice(Milk, "DRY-001", 800)), T0.AddMinutes(1), T0)
            .Value.ShouldBe(SourceChange.Updated);
        list.Lines.Single(l => l.ProductId == Water).MinPrice.ShouldBe(1400);
        list.DomainEvents.ShouldBeEmpty();

        list.ApplyFromSource("1", Sales, List(true, new SourcePrice(Water, "BEV-001", 1300), new SourcePrice(Milk, "DRY-001", 800)), T0.AddMinutes(2), T0)
            .IsSuccess.ShouldBeTrue();

        var water = list.Lines.Single(l => l.ProductId == Water);
        (water.Id, water.Price, water.MinPrice).ShouldBe((waterLine, 1300m, 1300m));
        list.Lines.Single(l => l.ProductId == Milk).MinPrice.ShouldBe(750);
        var alert = list.DomainEvents.OfType<PricesBelowMinimumEvent>().Single();
        (alert.Code, alert.CompanyId, alert.PriceListId).ShouldBe(("WHL", CompanyId, list.Id));
        alert.Items.ShouldBe([new LoweredMinimum(Water, "BEV-001", 1400, 1300)]);
    }

    [Fact]
    public void ProductRemovedFromTheErpList_LeavesTheReplica()
    {
        var list = NewList(new SourcePrice(Water, "BEV-001", 1500), new SourcePrice(Milk, "DRY-001", 800));

        list.ApplyFromSource("1", Sales, List(true, new SourcePrice(Milk, "DRY-001", 800)), T0.AddMinutes(1), T0).IsSuccess.ShouldBeTrue();

        list.Lines.Select(l => l.ProductId).ShouldBe([Milk]);
    }

    [Fact]
    public void MinPrice_MustBePositiveAndNotAboveThePrice_ForProductsInTheList_BR05()
    {
        var list = NewList(new SourcePrice(Water, "BEV-001", 1500));

        list.SetMinPrices([new MinPriceInput(Water, 1600)]).Error.Code.ShouldBe("BR-05.InvalidMinPrice");
        list.SetMinPrices([new MinPriceInput(Water, 0)]).Error.Code.ShouldBe("BR-05.InvalidMinPrice");
        list.SetMinPrices([new MinPriceInput(Milk, 700)]).Error.Code.ShouldBe("Catalog.ProductNotInList");
        list.SetMinPrices([new MinPriceInput(Water, 1400), new MinPriceInput(Water, 1300)]).Error.Code.ShouldBe("Catalog.DuplicateProductInList");
        list.Lines.Single().MinPrice.ShouldBe(1500);

        list.SetMinPrices([new MinPriceInput(Water, 1500)]).IsSuccess.ShouldBeTrue();
        list.SetMinPrices([new MinPriceInput(Water, 1350)]).IsSuccess.ShouldBeTrue();
        list.Lines.Single().MinPrice.ShouldBe(1350);
    }

    [Fact]
    public void PriceList_InvalidSourceData_IsRejected_AndAnotherDefaultTakesTheFlag()
    {
        PriceList.FromSource(CompanyId, "1", Sales, List(true, new SourcePrice(Water, "BEV-001", 0)), T0, T0).IsFailure.ShouldBeTrue();
        PriceList.FromSource(CompanyId, "1", Sales, List(true, new SourcePrice(Water, "BEV-001", 10), new SourcePrice(Water, "BEV-001", 12)), T0, T0)
            .Error.Code.ShouldBe("Catalog.DuplicateProductInList");
        PriceList.FromSource(CompanyId, "1", Sales, List(true) with { ValidTo = new DateOnly(2025, 12, 31) }, T0, T0)
            .Error.Code.ShouldBe("Catalog.InvalidValidity");

        var list = NewList();
        list.YieldDefault();
        list.IsDefault.ShouldBeFalse();
        list.IsValidOn(new DateOnly(2026, 6, 1)).ShouldBeTrue();
    }
}
