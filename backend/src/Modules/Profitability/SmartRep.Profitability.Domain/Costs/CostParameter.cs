using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Domain.Costs;

/// <summary>تصنيف المعامل في سلسلة صافي الربح (الجدول 3-4).</summary>
public enum CostNature
{
    Variable = 0,
    Fixed = 1,
    Structural = 2,
    Capital = 3,
    Estimation = 4,
}

/// <summary>تعريف معامل تكلفة: المفتاح والاسم والوحدة وتصنيفه وقيمته الافتراضية.</summary>
public sealed record CostKeyDefinition(string Key, string Name, string Unit, CostNature Nature, decimal Default, string Basis);

/// <summary>
/// معاملات التكلفة (FR-23): لا يحدد النظام قيمها بنفسه، بل يضبطها المدير المالي وحده (BR-13) بتواريخ سريان.
/// كل قيد ربحية يحفظ رقم نسخة المعامل الذي احتُسب به (BR-16)، وتغيير المعامل لا يعيد احتساب الماضي (BR-14).
/// </summary>
public static class CostKeys
{
    public const string FuelPrice = "fuel.price";
    public const string FuelConsumption = "fuel.consumption";
    public const string Depreciation = "vehicle.depreciation_per_km";
    public const string HourCost = "rep.hour_cost";
    public const string RepMonthlyFixed = "rep.monthly_fixed";
    public const string WorkDays = "rep.work_days";
    public const string Commission = "rep.commission_percent";
    public const string SupervisionShare = "structure.supervision_monthly";
    public const string ManagementShare = "structure.manager_monthly";
    public const string RegionSupport = "structure.region_support_monthly";
    public const string PartnerAccountCommission = "partner.account_commission_percent";
    public const string CapitalRate = "capital.annual_rate";
    public const string EstimatedVisitKm = "estimate.km_per_visit";
    public const string EstimatedVisitMinutes = "estimate.minutes_per_visit";
    public const string EstimatedVisitsPerDay = "estimate.visits_per_day";
    public const string MaxVisitMinutes = "visit.max_minutes";

    public static readonly IReadOnlyList<CostKeyDefinition> All =
    [
        new(FuelPrice, "سعر لتر الوقود", "ر.ي/لتر", CostNature.Variable, 1_200, "المسافة × معدل الاستهلاك × سعر الوقود"),
        new(FuelConsumption, "استهلاك الوقود", "لتر/100 كم", CostNature.Variable, 12, "من مواصفات مركبات التوزيع"),
        new(Depreciation, "إهلاك المركبة والأجهزة", "ر.ي/كم", CostNature.Variable, 85, "المسافة × معدل الإهلاك لكل كيلومتر"),
        new(HourCost, "قيمة ساعة المندوب", "ر.ي/ساعة", CostNature.Variable, 1_600, "زمن الزيارة × تكلفة الساعة"),
        new(RepMonthlyFixed, "الراتب والبدلات والاتصالات والتأمين وإيجار المركبة", "ر.ي/شهر", CostNature.Fixed, 450_000, "توزَّع على أيام العمل ثم على زيارات اليوم"),
        new(WorkDays, "أيام العمل في الشهر", "يوم", CostNature.Fixed, 26, "أساس توزيع التكاليف الشهرية"),
        new(Commission, "عمولة المندوب", "% من صافي البيع", CostNature.Structural, 1.5m, "نسبة مضبوطة من قيمة البيع"),
        new(SupervisionShare, "حصة المشرف المباشر", "ر.ي/شهر لكل مندوب", CostNature.Structural, 90_000, "راتب المشرف ÷ عدد مناديبه، توزَّع على أيام العمل ثم على زيارات اليوم"),
        new(ManagementShare, "حصة مدير المبيعات", "ر.ي/شهر لكل مندوب", CostNature.Structural, 45_000, "راتب المدير ÷ عدد مناديب الفرع، توزَّع على أيام العمل ثم على زيارات اليوم"),
        new(RegionSupport, "تكاليف الدعم التشغيلي للمنطقة", "ر.ي/شهر لكل مندوب", CostNature.Structural, 25_000, "مكتب المنطقة ومستودعها وخدماتها ÷ عدد مناديبها، توزَّع على أيام العمل"),
        new(CapitalRate, "معدل تكلفة رأس المال", "% سنوياً", CostNature.Capital, 18, "مبلغ الدين × المعدل × مدة الدين، ويُحمَّل الرصيد المتأخر يومياً حتى يُسدَّد"),
        new(PartnerAccountCommission, "عمولة إدارة حساب الشريك والمنطقة", "% من صافي الطلبية", CostNature.Structural, 1, "عمولات مسؤولي الحساب والإدارة المخصصة لمنطقة الموزع/الوكيل"),
        new(EstimatedVisitKm, "متوسط الكيلومترات للزيارة", "كم", CostNature.Estimation, 3, "تقدير لحظي حتى إقفال الرحلة"),
        new(EstimatedVisitMinutes, "متوسط مدة الزيارة", "دقيقة", CostNature.Estimation, 20, "تقدير لحظي حتى إقفال الرحلة"),
        new(EstimatedVisitsPerDay, "متوسط الزيارات اليومية", "زيارة", CostNature.Estimation, 8, "تقدير حصة الزيارة من التكلفة اليومية"),
        new(MaxVisitMinutes, "أقصى مدة معقولة للزيارة", "دقيقة", CostNature.Estimation, 180, "زيارة تُركت مفتوحة (نسي المندوب الانصراف) لا يُحمَّل من وقتها أكثر من هذا الحد"),
    ];

    public static CostKeyDefinition? Find(string key) => All.FirstOrDefault(k => k.Key == key);
}

/// <summary>نسخة معامل سارية في فترة: من تاريخ، وحتى (اختياري). النسخ لا تُحذف ولا تتداخل.</summary>
public sealed class CostParameter : AuditableAggregateRoot
{
    private CostParameter(Guid id)
        : base(id)
    {
    }

    private CostParameter()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Key { get; private set; } = null!;

    public decimal Value { get; private set; }

    /// <summary>بداية سريان القيمة؛ التغيير لا يمس ربحية ما قبله.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>نهاية السريان؛ فارغ يعني القيمة الحالية.</summary>
    public DateOnly? EffectiveTo { get; private set; }

    /// <summary>اسم من حدد القيمة.</summary>
    public string SetByName { get; private set; } = null!;

    /// <summary>سبب التغيير.</summary>
    public string? Note { get; private set; }

    public bool CoversDate(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);

    public static Result<CostParameter> Create(Guid companyId, string key, decimal value, DateOnly from, string setBy, string? note)
    {
        if (CostKeys.Find(key) is null)
        {
            return ProfitabilityErrors.UnknownParameter;
        }

        if (value < 0)
        {
            return ProfitabilityErrors.InvalidValue;
        }

        return new CostParameter(SequentialGuid.New())
        {
            CompanyId = companyId,
            Key = key,
            Value = value,
            EffectiveFrom = from,
            SetByName = setBy,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
    }

    /// <summary>إغلاق النسخة السارية عند بدء نسخة جديدة (اليوم السابق لسريان الجديدة).</summary>
    public void CloseBefore(DateOnly nextFrom) => EffectiveTo = nextFrom.AddDays(-1);
}
