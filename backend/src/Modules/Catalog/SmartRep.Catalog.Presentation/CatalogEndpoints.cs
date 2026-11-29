using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Discounts;
using SmartRep.Catalog.Application.PriceLists;
using SmartRep.Catalog.Application.Products;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Catalog.Presentation;

public sealed record ProductListRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null, string? Category = null, bool? Active = null);

public sealed record UpdateProductRequest(string Name, string? Barcode, string Category, string? Brand, string Unit, int PackSize, decimal StandardCost, decimal TaxRate);

public sealed record SetActiveRequest(bool Active);

public sealed record UpdatePriceListRequest(string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record SetPricesRequest(IReadOnlyList<PriceInput> Prices);

/// <summary>نقاط API وحدة المنتجات والأسعار تحت <c>/api/v1/catalog</c>.</summary>
public static class CatalogEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var catalog = api.MapGroup("catalog");
        MapProducts(catalog.MapGroup("products").WithTags("Catalog - Products"));
        MapPriceLists(catalog.MapGroup("price-lists").WithTags("Catalog - Price lists"));
        MapDiscounts(catalog.MapGroup("discounts").WithTags("Catalog - Discounts"));
    }

    private static void MapProducts(RouteGroupBuilder products)
    {
        products.MapGet("", async ([AsParameters] ProductListRequest r, IQueryHandler<GetProductsQuery, PagedResult<ProductResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetProductsQuery(new PageRequest(r.Page, r.PageSize, r.Search), r.Category, r.Active), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("قائمة الأصناف مع سعر القائمة الافتراضية وهامش الربح");

        products.MapGet("categories", async (IQueryHandler<GetCategoriesQuery, IReadOnlyList<CategorySummary>> h, CancellationToken ct) =>
                (await h.Handle(new GetCategoriesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("الفئات وعدد أصناف كل فئة");

        products.MapGet("stats", async (IQueryHandler<GetProductStatsQuery, ProductStats> h, CancellationToken ct) =>
                (await h.Handle(new GetProductStatsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("مؤشرات الأصناف: العدد، متوسط الهامش، الأصناف ضعيفة الربحية");

        products.MapPost("", async (CreateProductCommand c, ICommandHandler<CreateProductCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/catalog/products/{id}"))
            .RequirePermission(Permissions.Catalog.Manage)
            .WithSummary("إضافة صنف")
            .ProducesValidationProblem();

        products.MapPut("{id:guid}", async (Guid id, UpdateProductRequest r, ICommandHandler<UpdateProductCommand> h, CancellationToken ct) =>
                (await h.Handle(new UpdateProductCommand(id, r.Name, r.Barcode, r.Category, r.Brand, r.Unit, r.PackSize, r.StandardCost, r.TaxRate), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.Manage)
            .WithSummary("تعديل صنف");

        products.MapPut("{id:guid}/active", async (Guid id, SetActiveRequest r, ICommandHandler<SetProductActiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetProductActiveCommand(id, r.Active), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.Manage)
            .WithSummary("إيقاف صنف أو إعادة تفعيله (لا حذف)");
    }

    private static void MapPriceLists(RouteGroupBuilder lists)
    {
        lists.MapGet("", async (IQueryHandler<GetPriceListsQuery, IReadOnlyList<PriceListResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetPriceListsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("قوائم الأسعار");

        lists.MapGet("{id:guid}", async (Guid id, IQueryHandler<GetPriceListQuery, PriceListDetailResponse> h, CancellationToken ct) =>
                (await h.Handle(new GetPriceListQuery(id), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("قائمة أسعار بأسطرها وهامش كل صنف");

        lists.MapPost("", async (CreatePriceListCommand c, ICommandHandler<CreatePriceListCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/catalog/price-lists/{id}"))
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("إنشاء قائمة أسعار (اختيارياً نسخاً من قائمة أخرى مع نسبة تعديل)")
            .ProducesValidationProblem();

        lists.MapPut("{id:guid}", async (Guid id, UpdatePriceListRequest r, ICommandHandler<UpdatePriceListCommand> h, CancellationToken ct) =>
                (await h.Handle(new UpdatePriceListCommand(id, r.Name, r.Currency, r.ValidFrom, r.ValidTo), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("تعديل بيانات القائمة وسريانها");

        lists.MapPut("{id:guid}/prices", async (Guid id, SetPricesRequest r, ICommandHandler<SetPriceListPricesCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetPriceListPricesCommand(id, r.Prices), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("حفظ أسعار القائمة دفعة واحدة (BR-05: الحد الأدنى ≤ السعر)");

        lists.MapPost("{id:guid}/default", async (Guid id, ICommandHandler<SetDefaultPriceListCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetDefaultPriceListCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("تعيين القائمة الافتراضية");

        lists.MapPut("{id:guid}/active", async (Guid id, SetActiveRequest r, ICommandHandler<SetPriceListActiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetPriceListActiveCommand(id, r.Active), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("إيقاف قائمة أو إعادة تفعيلها");
    }

    private static void MapDiscounts(RouteGroupBuilder discounts)
    {
        discounts.MapGet("", async (IQueryHandler<GetDiscountRulesQuery, IReadOnlyList<DiscountRuleResponse>> h, CancellationToken ct) =>
                (await h.Handle(new GetDiscountRulesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("قواعد الخصم الكمي");

        discounts.MapPost("", async (CreateDiscountRuleCommand c, ICommandHandler<CreateDiscountRuleCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(c, ct)).ToCreated(id => $"/api/v1/catalog/discounts/{id}"))
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("إضافة قاعدة خصم")
            .ProducesValidationProblem();

        discounts.MapPut("{id:guid}/active", async (Guid id, SetActiveRequest r, ICommandHandler<SetDiscountRuleActiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetDiscountRuleActiveCommand(id, r.Active), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("إيقاف قاعدة خصم أو إعادة تفعيلها");
    }
}
