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

public sealed record DiscountActiveRequest(bool Active);

public sealed record SetMinPricesRequest(IReadOnlyList<MinPriceInput> Prices);

/// <summary>
/// نقاط API وحدة المنتجات والأسعار تحت <c>/api/v1/catalog</c>. الفئات والأصناف وقوائم الأسعار وأسعارها نسخ قراءة من الـ ERP
/// (ADR-0009): لا إنشاء ولا تعديل ولا إيقاف لها هنا. ما تملكه المنصة: الحد الأدنى للسعر وقواعد الخصم الكمي (D3.1).
/// </summary>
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
            .WithSummary("قائمة الأصناف من الـ ERP مع سعر القائمة الافتراضية؛ التكلفة والهامش لمن يملك قراءة الربحية");

        products.MapGet("categories", async (IQueryHandler<GetCategoriesQuery, IReadOnlyList<CategorySummary>> h, CancellationToken ct) =>
                (await h.Handle(new GetCategoriesQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("فئات الأصناف من الـ ERP وعدد أصناف كل فئة");

        products.MapGet("stats", async (IQueryHandler<GetProductStatsQuery, ProductStats> h, CancellationToken ct) =>
                (await h.Handle(new GetProductStatsQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Catalog.Read)
            .WithSummary("مؤشرات الأصناف: العدد، ومتوسط الهامش والأصناف ضعيفة الربحية لمن يملك قراءة الربحية");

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
            .WithSummary("قائمة أسعار بأسطرها وحدودها الدنيا؛ التكلفة والهامش لمن يملك قراءة الربحية");

        lists.MapPut("{id:guid}/min-prices", async (Guid id, SetMinPricesRequest r, ICommandHandler<SetMinPricesCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetMinPricesCommand(id, r.Prices), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("ضبط الحد الأدنى لأسعار أصناف في القائمة (D3.1، BR-05: أكبر من صفر ولا يتجاوز السعر)");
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

        discounts.MapPut("{id:guid}/active", async (Guid id, DiscountActiveRequest r, ICommandHandler<SetDiscountRuleActiveCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetDiscountRuleActiveCommand(id, r.Active), ct)).ToNoContent())
            .RequirePermission(Permissions.Catalog.PricesManage)
            .WithSummary("إيقاف قاعدة خصم أو إعادة تفعيلها");
    }
}
