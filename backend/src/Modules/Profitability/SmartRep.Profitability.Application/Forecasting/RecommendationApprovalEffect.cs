using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Analysis;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Forecasting;

/// <summary>
/// أثر الاعتماد النهائي للتوصية (UC-35 الخطوة 6): يُطبَّق الإجراء في الوحدة المعنية عبر عقدها، ويُسجَّل أثره على
/// التوصية. يُنفَّذ بعد حفظ القرار وآمن للتكرار (F2.2)، وفشل التطبيق (كهدف شهر معتمد سلفاً) يجعل الطلب «تعذّر التنفيذ» بسببه.
/// </summary>
public sealed class RecommendationApprovalEffect(
    IProfitabilityDbContext db, IPlanningActions planning, ICommercialControl credit, TimeProvider time) : IApprovalEffect
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => ApprovalTypes.Recommendation;

    public async Task<Result> ApplyAsync(ApprovalOutcome outcome, CancellationToken cancellationToken)
    {
        var r = await db.Recommendations.IgnoreQueryFilters([QueryFilters.DataScope]).FirstOrDefaultAsync(x => x.Id == outcome.SourceId, cancellationToken);
        if (r is null)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        if (r.Status != RecommendationStatus.Submitted)
        {
            return Result.Success(); // حدث مُعاد (F2.2): طُبِّق القرار على التوصية من قبل، فلا يُطبَّق مرتين
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (outcome.Decision == ApprovalDecision.Reject)
        {
            r.MarkRejected(outcome.DecidedByName, outcome.Note, now);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        if (outcome.Decision == ApprovalDecision.Return)
        {
            r.ReturnForReview(outcome.DecidedByName, outcome.Note, now);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var args = JsonDocument.Parse(r.ParametersJson).RootElement;
        var reason = $"توصية معتمدة: {r.Title}";
        string applied;
        switch (r.Action)
        {
            case RecommendationAction.CreditFreeze when args.TryGetProperty("partnerId", out var partner):
                if (!await credit.SetPartnerCreditHoldAsync(partner.GetGuid(), true, reason, cancellationToken))
                {
                    return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
                }

                applied = $"جُمِّد ائتمان الشريك {r.CenterName}: كل طلبياته تمر بالاعتماد";
                break;

            case RecommendationAction.CreditFreeze:
            {
                var ids = args.GetProperty("customers").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
                var count = await credit.SetCustomersCreditHoldAsync(ids, true, reason, cancellationToken);
                applied = $"جُمِّد البيع الآجل لـ {count} عميل: البيع لهم نقداً فقط";
                break;
            }

            case RecommendationAction.RouteAdjustment:
            {
                var ids = args.GetProperty("customers").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
                var plan = await planning.ProposeRoutePlanAsync(r.CenterId, ids, "تعديل مسار بتوصية معتمدة", outcome.DecidedById, outcome.DecidedByName, cancellationToken);
                if (plan.IsFailure)
                {
                    return Result.Failure(plan.Error);
                }

                applied = $"أُنشئت خطة الأسبوع القادم مسودةً بدون {ids.Count} عميل خاسر — بانتظار رفع المشرف";
                break;
            }

            case RecommendationAction.TermsReview:
            {
                var percent = args.GetProperty("proposedPercent").GetDecimal();
                if (!await credit.SetPartnerTradeDiscountAsync(args.GetProperty("partnerId").GetGuid(), percent, cancellationToken))
                {
                    return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
                }

                applied = $"عُدّل الخصم التجاري للشريك {r.CenterName} إلى {percent.ToString("0.##", CultureInfo.InvariantCulture)}% — يسري على طلبياته القادمة";
                break;
            }

            case RecommendationAction.StrategicQuota:
            {
                var month = args.GetProperty("month").GetDateTime();
                var mix = args.GetProperty("mix").Deserialize<List<ProposedMixLine>>(Json) ?? [];
                var target = await planning.ProposeTargetAsync(
                    r.CenterId, DateOnly.FromDateTime(month), mix, "حصص الأصناف الاستراتيجية بتوصية معتمدة", outcome.DecidedById, outcome.DecidedByName, cancellationToken);
                if (target.IsFailure)
                {
                    return Result.Failure(target.Error);
                }

                applied = $"أُنشئ هدف {month:yyyy-MM} مسودةً بمزيج الأصناف الاستراتيجية — بانتظار الاعتماد في شاشة الأهداف";
                break;
            }

            default:
                return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        r.MarkApplied(outcome.DecidedByName, outcome.Note, applied, now);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
