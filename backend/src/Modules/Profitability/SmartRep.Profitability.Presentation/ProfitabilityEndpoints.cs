using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Application.Forecasting;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.Profitability.Application.Reports;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Presentation;

/// <summary>مرشح التقارير من سلسلة الاستعلام (الفترة وأي بُعد).</summary>
public sealed record ProfitFilterRequest(
    DateOnly? From = null, DateOnly? To = null, Guid? BranchId = null, Guid? TeamId = null, Guid? RepId = null,
    Guid? CustomerId = null, Guid? ProductId = null, Guid? TerritoryId = null, string? Category = null, string? Channel = null, Guid? PartnerId = null)
{
    public ProfitFilter ToFilter() => new(From, To, BranchId, TeamId, RepId, CustomerId, ProductId, TerritoryId, Category, Channel, PartnerId);
}

public sealed record SetParameterBody(decimal Value, DateOnly EffectiveFrom, string? Note);

public sealed record DismissBody(string Reason);

/// <summary>نقاط API وحدة الربحية تحت <c>/api/v1/profit</c>.</summary>
public static class ProfitabilityEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        // F3.13: الربحية كلها مبنية على التكلفة، فلا تُفتح لمن لا يملك catalog.cost.read ولو مُنح صلاحيتها وحدها
        var profit = api.MapGroup("profit").WithTags("Profitability").RequirePermission(Permissions.Catalog.CostRead);

        profit.MapGet("overview", async ([AsParameters] ProfitFilterRequest f, IQueryHandler<GetProfitOverviewQuery, ProfitOverview> h, CancellationToken ct) =>
                (await h.Handle(new GetProfitOverviewQuery(f.ToFilter()), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("سلسلة صافي الربح للفترة مع المقارنة بالفترة السابقة والاتجاه اليومي وهيكل التكاليف");

        profit.MapGet("ranking", async (ProfitDimension? dimension, [AsParameters] ProfitFilterRequest f, IQueryHandler<GetProfitRankingQuery, ProfitRanking> h, CancellationToken ct) =>
                (await h.Handle(new GetProfitRankingQuery(dimension ?? ProfitDimension.Rep, f.ToFilter()), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("صافي الربح حسب البُعد (مندوب، عميل، صنف، فئة، منطقة، فريق، فرع، مراكز الربحية، الشركاء، القنوات) مع ترتيبي المبيعات والربح");

        profit.MapGet("target-integrity", async (DateOnly? month, IQueryHandler<GetTargetIntegrityQuery, TargetIntegrityReport> h, CancellationToken ct) =>
                (await h.Handle(new GetTargetIntegrityQuery(month), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("كشف تحايل الأهداف (FR-28): إنجاز الهدف النقدي مقابل إنجاز مزيج المنتجات وأثر المزيج والخصم على الربح");

        profit.MapGet("operations", async (bool? lossOnly, string? search, int? page, int? pageSize, [AsParameters] ProfitFilterRequest f,
                IQueryHandler<GetProfitOperationsQuery, PagedResult<ProfitOperationRow>> h, CancellationToken ct) =>
                (await h.Handle(new GetProfitOperationsQuery(f.ToFilter(), lossOnly ?? false, search, page ?? 1, pageSize ?? 25), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("ربحية العمليات (فواتير، مرتجعات، زيارات بلا بيع، رحلات)");

        profit.MapGet("operations/{sourceId:guid}", async (Guid sourceId, IQueryHandler<GetProfitOperationQuery, ProfitOperationDetail> h, CancellationToken ct) =>
                (await h.Handle(new GetProfitOperationQuery(sourceId), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("تفصيل ربحية عملية: كل قيد بأساس احتسابه ونسخ المعاملات (BR-16)");

        profit.MapGet("alerts", async (bool? openOnly, IQueryHandler<GetProfitAlertsQuery, ProfitAlertsResult> h, CancellationToken ct) =>
                (await h.Handle(new GetProfitAlertsQuery(openOnly ?? true), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.AlertsReceive)
            .WithSummary("إنذارات الخسارة (BR-18)");

        profit.MapPost("alerts/{id:guid}/ack", async (Guid id, ICommandHandler<AcknowledgeProfitAlertCommand> h, CancellationToken ct) =>
                (await h.Handle(new AcknowledgeProfitAlertCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Profitability.AlertsReceive)
            .WithSummary("الاطلاع على إنذار");

        // ---------- التنبؤ والتوصيات ومفاضلة القنوات (FR-29..32) ----------
        profit.MapGet("forecast", async (IQueryHandler<GetForecastQuery, ForecastBoard> h, CancellationToken ct) =>
                (await h.Handle(new GetForecastQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("آخر تنبؤ لكل مركز ربحية في النطاق: الحالة والتقدير والمؤشرات المسببة (UC-34)");

        profit.MapPost("forecast/run", async (ICommandHandler<RunForecastCommand, ForecastRunSummary> h, CancellationToken ct) =>
                (await h.Handle(new RunForecastCommand(), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.AlertsReceive)
            .WithSummary("تشغيل التحليل الآن (يعمل دورياً كل ليلة)");

        profit.MapGet("recommendations", async (RecommendationStatus? status, IQueryHandler<GetRecommendationsQuery, IReadOnlyList<RecommendationView>> h, CancellationToken ct) =>
                (await h.Handle(new GetRecommendationsQuery(status), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("التوصيات الوقائية بحالاتها (FR-31)");

        profit.MapPost("recommendations/{id:guid}/accept", async (Guid id, ICommandHandler<AcceptRecommendationCommand> h, CancellationToken ct) =>
                (await h.Handle(new AcceptRecommendationCommand(id), ct)).ToNoContent())
            .RequirePermission(Permissions.Profitability.RecommendationsDecide)
            .WithSummary("قبول التوصية ورفعها للاعتماد؛ لا تُطبَّق إلا بعد القرار النهائي");

        profit.MapPost("recommendations/{id:guid}/dismiss", async (Guid id, DismissBody b, ICommandHandler<DismissRecommendationCommand> h, CancellationToken ct) =>
                (await h.Handle(new DismissRecommendationCommand(id, b.Reason), ct)).ToNoContent())
            .RequirePermission(Permissions.Profitability.RecommendationsDecide)
            .WithSummary("رفض التوصية بسبب مسجّل");

        profit.MapGet("partner-mix", async (DateOnly? from, DateOnly? to, IQueryHandler<GetPartnerMixQuery, PartnerMixReport> h, CancellationToken ct) =>
                (await h.Handle(new GetPartnerMixQuery(from, to), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("كشف حقيقة الهوامش لدى الشركاء: مزيج مسحوباتهم مقابل مزيج الشركة وما يضيع من مجمل الربح");

        profit.MapGet("channel-comparison", async (DateOnly? from, DateOnly? to, IQueryHandler<GetChannelComparisonQuery, ChannelComparison> h, CancellationToken ct) =>
                (await h.Handle(new GetChannelComparisonQuery(from, to), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("مفاضلة القنوات: تكلفة الشريك الفعلية مقابل تغطية منطقته بالمناديب (FR-32)");

        profit.MapGet("parameters", async (IQueryHandler<GetCostParametersQuery, IReadOnlyList<CostParameterView>> h, CancellationToken ct) =>
                (await h.Handle(new GetCostParametersQuery(), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.Read)
            .WithSummary("معاملات التكلفة: السارية والقادمة وسجل النسخ");

        profit.MapPost("parameters/{key}", async (string key, SetParameterBody b, ICommandHandler<SetCostParameterCommand, Guid> h, CancellationToken ct) =>
                (await h.Handle(new SetCostParameterCommand(key, b.Value, b.EffectiveFrom, b.Note), ct)).ToOk())
            .RequirePermission(Permissions.Profitability.CostParametersManage)
            .WithSummary("نسخة جديدة لمعامل تكلفة تسري من اليوم أو بعده (BR-13، BR-14)");
    }
}
