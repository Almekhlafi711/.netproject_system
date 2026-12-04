using SmartRep.Profitability.Domain.Analysis;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Domain.Forecasting;

public enum RecommendationStatus
{
    /// <summary>اقترحها المحرك وتنتظر مراجعة مدير المبيعات.</summary>
    Proposed = 0,

    /// <summary>قبلها مدير المبيعات ورُفعت لدورة الاعتماد.</summary>
    Submitted = 1,

    /// <summary>اعتُمدت وطُبّقت في الوحدة المعنية.</summary>
    Applied = 2,

    /// <summary>رفضها مدير المبيعات بسبب.</summary>
    Dismissed = 3,

    /// <summary>رفضها المعتمِد فعادت بلا تطبيق.</summary>
    Rejected = 4,
}

/// <summary>
/// توصية وقائية لطرف متراجع (FR-31 / UC-35): الإجراء ومعطياته وأثره المتوقع وسببه. لا تُطبَّق إلا بعد اعتمادها:
/// يقبلها مدير المبيعات فتُرفع للاعتماد، وعند الاعتماد النهائي تُطبَّق في الوحدة المعنية ويُسجَّل أثرها.
/// </summary>
public sealed class Recommendation : AggregateRoot
{
    private Recommendation(Guid id)
        : base(id)
    {
    }

    private Recommendation()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TeamId { get; private set; }

    /// <summary>التنبؤ الذي نشأت عنه التوصية.</summary>
    public Guid ForecastId { get; private set; }

    /// <summary>نوع مركز الربحية (مندوب، عميل، شريك...).</summary>
    public string CenterKind { get; private set; } = null!;

    /// <summary>المركز المعني.</summary>
    public Guid CenterId { get; private set; }

    /// <summary>اسم المركز (نسخة للعرض).</summary>
    public string CenterName { get; private set; } = null!;

    public RecommendationAction Action { get; private set; }

    /// <summary>سبب التراجع الذي تعالجه التوصية.</summary>
    public DeclineCause Cause { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>المبرر بالأرقام.</summary>
    public string Rationale { get; private set; } = null!;

    /// <summary>الأثر الشهري المتوقع على صافي الربح (ريال).</summary>
    public decimal ExpectedMonthlyImpact { get; private set; }

    /// <summary>معطيات الإجراء (JSON): العملاء المستبعدون أو المجمَّدون، أو مزيج الهدف المقترح.</summary>
    public string ParametersJson { get; private set; } = "{}";

    public RecommendationStatus Status { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    /// <summary>سبب الاستبعاد إن رُفضت.</summary>
    public string? DismissReason { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public string? DecisionNote { get; private set; }

    /// <summary>ما نُفّذ فعلاً عند التطبيق.</summary>
    public string? AppliedResult { get; private set; }

    public static Recommendation Create(
        ProfitForecast forecast, RecommendationAction action, string title, string rationale, decimal impact, string parametersJson, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            CompanyId = forecast.CompanyId,
            BranchId = forecast.BranchId,
            TeamId = forecast.TeamId,
            ForecastId = forecast.Id,
            CenterKind = forecast.CenterKind,
            CenterId = forecast.CenterId,
            CenterName = forecast.CenterName,
            Action = action,
            Cause = forecast.PrimaryCause,
            Title = title.Length > 200 ? title[..200] : title,
            Rationale = rationale.Length > 2000 ? rationale[..2000] : rationale,
            ExpectedMonthlyImpact = Math.Round(impact, 0),
            ParametersJson = parametersJson,
            Status = RecommendationStatus.Proposed,
            CreatedAtUtc = nowUtc,
        };

    public bool IsOpen => Status is RecommendationStatus.Proposed or RecommendationStatus.Submitted;

    /// <summary>قبول مدير المبيعات: تُرفع لدورة الاعتماد (UC-35 الخطوة 5).</summary>
    public Result Submit(string byName, DateTime nowUtc)
    {
        if (Status != RecommendationStatus.Proposed)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotProposed);
        }

        Status = RecommendationStatus.Submitted;
        ReviewedByName = byName;
        ReviewedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// التوصية المقبولة تطلب اعتماد المدير العام: الطلب يُحفظ مع قبولها في معاملته، ويفتحه المحرك بعد الحفظ (F2.2b).
    /// </summary>
    public void RequestApproval(ApprovalRequestedEvent request)
    {
        if (Status != RecommendationStatus.Submitted || !request.IsFor(ApprovalTypes.Recommendation, Id))
        {
            throw new InvalidOperationException("لا تطلب الاعتماد إلا توصية مقبولة، بطلب لها.");
        }

        Raise(request);
    }

    /// <summary>رفض مدير المبيعات: تُغلق مع تسجيل السبب.</summary>
    public Result Dismiss(string byName, string reason, DateTime nowUtc)
    {
        if (Status != RecommendationStatus.Proposed)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotProposed);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(ProfitabilityErrors.DismissReasonRequired);
        }

        Status = RecommendationStatus.Dismissed;
        ReviewedByName = byName;
        ReviewedAtUtc = nowUtc;
        DismissReason = reason.Trim();
        return Result.Success();
    }

    public void MarkApplied(string decidedBy, string? note, string result, DateTime nowUtc)
    {
        Status = RecommendationStatus.Applied;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
        AppliedResult = result.Length > 500 ? result[..500] : result;
    }

    public void MarkRejected(string decidedBy, string? note, DateTime nowUtc)
    {
        Status = RecommendationStatus.Rejected;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }

    /// <summary>أعادها المعتمِد للتعديل: ترجع لمراجعة مدير المبيعات.</summary>
    public void ReturnForReview(string decidedBy, string? note, DateTime nowUtc)
    {
        Status = RecommendationStatus.Proposed;
        DecidedByName = decidedBy;
        DecisionNote = note;
        DecidedAtUtc = nowUtc;
    }
}
