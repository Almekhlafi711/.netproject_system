using System.Globalization;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>المعاملات السارية في تاريخ العملية: القيمة ومعرّف النسخة (BR-14، BR-16).</summary>
public sealed class ParameterSet(IReadOnlyDictionary<string, (Guid Id, decimal Value)> values)
{
    public decimal this[string key] => values.TryGetValue(key, out var v) ? v.Value : CostKeys.Find(key)?.Default ?? 0;

    public string Ref(params string[] keys) => string.Join(',', keys.Select(k => values.TryGetValue(k, out var v) ? v.Id.ToString("N")[..8] : "default"));
}

/// <summary>سطر صافي لعملية (للتوزيع النسبي للتكاليف على الأسطر).</summary>
public sealed record WeightedLine(Guid ProductId, string ProductName, string Category, decimal Net);

/// <summary>
/// محرك التكلفة اللحظي (FR-24): يحوّل حقائق العملية إلى قيود ربحية وفق نموذج الاحتساب (الجدول 3-4).
/// دوال نقية بلا قاعدة بيانات: المدخلات حقائق ومعاملات، والمخرجات قيود — فتُختبر كل قاعدة بمعزل.
/// </summary>
public static class ProfitEngine
{
    private static string N(decimal v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// قيود الفاتورة لحظة ترحيلها: الإيراد والخصم وتكلفة البضاعة لكل سطر، ثم العمولة وتكلفة الائتمان (للآجل)،
    /// وتقدير الحصة الميدانية للزيارة (إن كانت أول فاتورة فيها) — موزعة على الأسطر بنسبة صافيها.
    /// </summary>
    public static IReadOnlyList<EntryDraft> ForInvoice(InvoicePostedEvent e, ParameterSet p, bool chargeVisitEstimate)
    {
        var drafts = new List<EntryDraft>();
        foreach (var l in e.Lines)
        {
            drafts.Add(new EntryDraft(ProfitComponent.GrossSales, l.Gross, l.ProductId, l.ProductName, l.Category, l.Quantity));
            if (l.Discount != 0)
            {
                drafts.Add(new EntryDraft(ProfitComponent.Discount, -l.Discount, l.ProductId, l.ProductName, l.Category));
            }

            drafts.Add(new EntryDraft(ProfitComponent.Cogs, -l.Cost, l.ProductId, l.ProductName, l.Category, l.Quantity, "الكمية × التكلفة المثبّتة على سطر الفاتورة (BR-15)"));
        }

        var lines = e.Lines.Select(l => new WeightedLine(l.ProductId, l.ProductName, l.Category, l.Net)).ToList();
        var net = lines.Sum(l => l.Net);

        var commissionPct = p[CostKeys.Commission];
        drafts.AddRange(Spread(lines, net * commissionPct / 100, ProfitComponent.Commission,
            $"صافي البيع {N(net)} × {N(commissionPct)}%", p.Ref(CostKeys.Commission)));

        if (e.IsCredit && e.TermDays > 0)
        {
            var rate = p[CostKeys.CapitalRate];
            var credit = e.Total * rate / 100 * e.TermDays / 365;
            drafts.AddRange(Spread(lines, credit, ProfitComponent.CreditCost,
                $"الدين {N(e.Total)} × {N(rate)}% سنوياً × {e.TermDays} يوماً ÷ 365", p.Ref(CostKeys.CapitalRate)));
        }

        if (chargeVisitEstimate)
        {
            var (amount, basis) = VisitEstimate(p);
            drafts.AddRange(Spread(lines, amount, ProfitComponent.FieldEstimate, basis,
                p.Ref(CostKeys.EstimatedVisitKm, CostKeys.FuelPrice, CostKeys.FuelConsumption, CostKeys.Depreciation, CostKeys.HourCost, CostKeys.RepMonthlyFixed, CostKeys.SupervisionShare),
                isEstimate: true));
        }

        return drafts;
    }

    /// <summary>تقدير تكلفة زيارة واحدة قبل إقفال الرحلة (وقود وإهلاك ووقت وحصة يوم ثابتة وهيكلية).</summary>
    public static (decimal Amount, string Basis) VisitEstimate(ParameterSet p)
    {
        var km = p[CostKeys.EstimatedVisitKm];
        var fuel = km * p[CostKeys.FuelConsumption] / 100 * p[CostKeys.FuelPrice];
        var dep = km * p[CostKeys.Depreciation];
        var time = p[CostKeys.EstimatedVisitMinutes] / 60 * p[CostKeys.HourCost];
        var perDay = Math.Max(1, p[CostKeys.EstimatedVisitsPerDay]);
        var days = Math.Max(1, p[CostKeys.WorkDays]);
        var fixedShare = p[CostKeys.RepMonthlyFixed] / days / perDay;
        var structural = Hierarchy(p) / days / perDay;
        var total = fuel + dep + time + fixedShare + structural;
        return (total, $"تقدير زيارة: وقود {N(fuel)} + إهلاك {N(dep)} + وقت {N(time)} + ثابتة {N(fixedShare)} + إشراف وإدارة ودعم منطقة {N(structural)}");
    }

    /// <summary>تكلفة الهيكل الإداري الشهرية لكل مندوب: المشرف المباشر + مدير المبيعات + دعم المنطقة.</summary>
    public static decimal Hierarchy(ParameterSet p) => p[CostKeys.SupervisionShare] + p[CostKeys.ManagementShare] + p[CostKeys.RegionSupport];

    /// <summary>مفاتيح الهيكل الإداري (لمراجع القيود).</summary>
    public static readonly string[] HierarchyKeys = [CostKeys.SupervisionShare, CostKeys.ManagementShare, CostKeys.RegionSupport];

    /// <summary>حصص الهيكل الإداري ليوم عمل: كل طرف بمكوّنه وأساسه.</summary>
    public static IReadOnlyList<(ProfitComponent Component, decimal Amount, string Basis)> HierarchyDay(ParameterSet p)
    {
        var days = Math.Max(1, p[CostKeys.WorkDays]);
        return
        [
            (ProfitComponent.StructuralShare, p[CostKeys.SupervisionShare] / days, $"المشرف المباشر {N(p[CostKeys.SupervisionShare])} شهرياً ÷ {N(days)} يوم عمل"),
            (ProfitComponent.ManagementShare, p[CostKeys.ManagementShare] / days, $"مدير المبيعات {N(p[CostKeys.ManagementShare])} شهرياً ÷ {N(days)} يوم عمل"),
            (ProfitComponent.RegionSupport, p[CostKeys.RegionSupport] / days, $"دعم المنطقة {N(p[CostKeys.RegionSupport])} شهرياً ÷ {N(days)} يوم عمل"),
        ];
    }

    /// <summary>المرتجع: عكس الإيراد الصافي وتكلفة البضاعة بالقيم الأصلية (BR-15)، وعكس عمولته.</summary>
    public static IReadOnlyList<EntryDraft> ForReturn(ReturnPostedEvent e, ParameterSet p)
    {
        var drafts = new List<EntryDraft>();
        var pct = p[CostKeys.Commission];
        foreach (var l in e.Lines)
        {
            drafts.Add(new EntryDraft(ProfitComponent.ReturnedSales, -l.Net, l.ProductId, l.ProductName, l.Category, -l.Quantity, $"عكس صافي البيع الأصلي لـ {N(l.Quantity)} وحدة"));
            drafts.Add(new EntryDraft(ProfitComponent.ReturnedCogs, l.Cost, l.ProductId, l.ProductName, l.Category, -l.Quantity, "عكس التكلفة الأصلية المثبّتة (BR-15)"));
            drafts.Add(new EntryDraft(ProfitComponent.Commission, l.Net * pct / 100, l.ProductId, l.ProductName, l.Category, 0, "عكس عمولة المرتجع", p.Ref(CostKeys.Commission)));
        }

        return drafts;
    }

    // ---------- قناة الموزعين والوكلاء (الجدول 3-5) ----------

    /// <summary>
    /// قيود طلبية الشريك لحظة ترحيلها: الإيراد بسعر القائمة، والخصم التجاري المتفق عليه، وتكلفة البضاعة المثبّتة،
    /// وتمويل الائتمان بأجله (يُصحَّح عند التحصيل بالمدة الفعلية). الحافز والنقل والترويج تُحمَّل بأحداثها.
    /// </summary>
    public static IReadOnlyList<EntryDraft> ForPartnerOrder(PartnerOrderPostedEvent e, ParameterSet p)
    {
        var drafts = new List<EntryDraft>();
        foreach (var l in e.Lines)
        {
            drafts.Add(new EntryDraft(ProfitComponent.GrossSales, l.Gross, l.ProductId, l.ProductName, l.Category, l.Quantity, "الكمية × سعر القائمة"));
            if (l.TradeDiscount != 0)
            {
                drafts.Add(new EntryDraft(ProfitComponent.TradeDiscount, -l.TradeDiscount, l.ProductId, l.ProductName, l.Category, 0, "نسبة الخصم التجاري المتفق عليها × قيمة السطر"));
            }

            drafts.Add(new EntryDraft(ProfitComponent.Cogs, -l.Cost, l.ProductId, l.ProductName, l.Category, l.Quantity, "الكمية × التكلفة المثبّتة على سطر الطلبية (BR-15)"));
        }

        var lines = e.Lines.Select(l => new WeightedLine(l.ProductId, l.ProductName, l.Category, l.Net)).ToList();
        var net = lines.Sum(l => l.Net);
        var accountPct = p[CostKeys.PartnerAccountCommission];
        if (accountPct > 0)
        {
            drafts.AddRange(Spread(lines, net * accountPct / 100, ProfitComponent.Commission,
                $"عمولة إدارة الحساب والمنطقة: صافي الطلبية {N(net)} × {N(accountPct)}%", p.Ref(CostKeys.PartnerAccountCommission)));
        }

        if (e.TermDays > 0)
        {
            var rate = p[CostKeys.CapitalRate];
            drafts.AddRange(Spread(lines, e.Total * rate / 100 * e.TermDays / 365, ProfitComponent.CreditCost,
                $"تمويل الائتمان: {N(e.Total)} × {N(rate)}% سنوياً × {e.TermDays} يوماً ÷ 365 (يُصحَّح عند التحصيل بالمدة الفعلية)", p.Ref(CostKeys.CapitalRate)));
        }

        return drafts;
    }

    /// <summary>مرتجع الشريك: عكس الصافي والتكلفة بقيم الطلبية الأصلية (BR-15)، وعكس عمولة إدارة الحساب عنه.</summary>
    public static IReadOnlyList<EntryDraft> ForPartnerReturn(PartnerReturnPostedEvent e, ParameterSet p)
    {
        var pct = p[CostKeys.PartnerAccountCommission];
        return e.Lines.SelectMany(l => new[]
        {
            new EntryDraft(ProfitComponent.ReturnedSales, -l.Net, l.ProductId, l.ProductName, l.Category, -l.Quantity, $"عكس صافي الطلبية الأصلية لـ {N(l.Quantity)} وحدة"),
            new EntryDraft(ProfitComponent.ReturnedCogs, l.Cost, l.ProductId, l.ProductName, l.Category, -l.Quantity, "عكس التكلفة الأصلية المثبّتة (BR-15)"),
            new EntryDraft(ProfitComponent.Commission, l.Net * pct / 100, l.ProductId, l.ProductName, l.Category, 0, "عكس عمولة إدارة الحساب عن المرتجع", p.Ref(CostKeys.PartnerAccountCommission)),
        }).Where(d => d.Amount != 0).ToList();
    }

    /// <summary>
    /// تكلفة حمل الدين المتأخر (FR-24): رصيد مستند تجاوز أجله يُحمَّل كل ليلة تكلفة الفرصة البديلة لأيام تأخره منذ آخر تحميل،
    /// فتتآكل ربحية العميل أو الشريك المتأخر يوماً بعد يوم ولا تنتظر السداد. عند التحصيل لا تُحمَّل هذه الأيام مرة ثانية.
    /// </summary>
    public static decimal OverdueCarry(decimal balance, int days, decimal annualRatePercent) =>
        days <= 0 || balance <= 0 ? 0 : Money.Round(balance * annualRatePercent / 100 * days / 365, Money.DisplayScale);

    /// <summary>
    /// الحافز الكمي المستحق عن الشهر حتى الآن: أعلى شريحة بلغتها كمية مسحوبات الشهر (بعد المرتجعات) × صافي مسحوباته.
    /// يُعاد احتسابه مع كل طلبية ومرتجع، ويُحمَّل الفرق عما سبق تحميله، فيبقى المحمَّل مطابقاً للشريحة الفعلية.
    /// </summary>
    public static (decimal Due, decimal Percent) IncentiveDue(decimal monthQuantity, decimal monthNet, IReadOnlyList<IncentiveTierFact> tiers)
    {
        var tier = tiers.Where(t => monthQuantity >= t.MinQuantity).OrderByDescending(t => t.MinQuantity).FirstOrDefault();
        return tier is null || monthNet <= 0 ? (0, 0) : (Money.Round(monthNet * tier.BonusPercent / 100, Money.DisplayScale), tier.BonusPercent);
    }

    /// <summary>
    /// تصحيح تكلفة الائتمان عند التحصيل (FR-24): التقدير لحظة البيع افترض السداد في الأجل؛ الفعلي = المبلغ × المعدل × مدة الدين الحقيقية.
    /// الموجب تكلفة إضافية لمن تأخر، والسالب وفر لمن سدّد قبل أجله.
    /// </summary>
    /// <param name="amount">المبلغ المحصّل من المستند.</param>
    /// <param name="actualDays">مدة الدين الفعلية من تاريخ المستند إلى التحصيل.</param>
    /// <param name="termDays">الأجل المتفق عليه (افترضه تقدير لحظة البيع).</param>
    /// <param name="annualRatePercent">معدل تكلفة رأس المال السنوي.</param>
    /// <param name="accruedLateDays">أيام التأخر التي حُمّلت سلفاً على رصيد المستند بالتحميل الليلي (فلا تُحمَّل مرتين).</param>
    public static decimal CreditTrueUp(decimal amount, int actualDays, int termDays, decimal annualRatePercent, int accruedLateDays = 0) =>
        Money.Round(amount * annualRatePercent / 100 * (Math.Max(0, actualDays) - termDays - Math.Max(0, accruedLateDays)) / 365, Money.DisplayScale);

    /// <summary>توزيع تكلفة على أيام (حملة ترويجية) بالتساوي، والفرق على آخر يوم.</summary>
    public static decimal[] SpreadDaily(decimal cost, int days) => Allocate(Enumerable.Repeat(1m, Math.Max(1, days)).ToList(), cost);

    /// <summary>التكاليف الفعلية لرحلة مقفلة: ما يخص الرحلة كلها، وما يخص كل زيارة بمدتها.</summary>
    public sealed record TripCosts(
        decimal Fuel, decimal Depreciation, decimal Fixed, IReadOnlyList<(ProfitComponent Component, decimal Amount, string Basis)> Hierarchy,
        string FuelBasis, string DepreciationBasis, string FixedBasis)
    {
        /// <summary>مجموع حصص الهيكل الإداري (مشرف + مدير + دعم منطقة) لليوم.</summary>
        public decimal Structural => Hierarchy.Sum(h => h.Amount);

        public decimal Shared => Fuel + Depreciation + Fixed + Structural;
    }

    public static TripCosts ForTrip(double distanceKm, ParameterSet p)
    {
        var km = (decimal)distanceKm;
        var days = Math.Max(1, p[CostKeys.WorkDays]);
        var fuel = km * p[CostKeys.FuelConsumption] / 100 * p[CostKeys.FuelPrice];
        var dep = km * p[CostKeys.Depreciation];
        var fixedDay = p[CostKeys.RepMonthlyFixed] / days;
        return new TripCosts(
            fuel, dep, fixedDay, HierarchyDay(p),
            $"{N(km)} كم × {N(p[CostKeys.FuelConsumption])} لتر/100 كم × {N(p[CostKeys.FuelPrice])}",
            $"{N(km)} كم × {N(p[CostKeys.Depreciation])} للكيلومتر",
            $"{N(p[CostKeys.RepMonthlyFixed])} شهرياً ÷ {N(days)} يوم عمل");
    }

    public static decimal TimeCost(int minutes, ParameterSet p) => minutes / 60m * p[CostKeys.HourCost];

    /// <summary>
    /// مدة الزيارة المحمّلة: الفعلية، إلا إن تجاوزت الحد المعقول (زيارة تُركت مفتوحة) فتُحدّ به، كي لا يشوّه خطأ إدخال
    /// ربحية العميل. يُعاد ما إذا حُدّت ليُذكر في أساس القيد.
    /// </summary>
    public static (int Minutes, bool Capped) BillableMinutes(int actual, ParameterSet p)
    {
        var cap = (int)Math.Max(1, p[CostKeys.MaxVisitMinutes]);
        return actual > cap ? (cap, true) : (Math.Max(0, actual), false);
    }

    /// <summary>توزيع مبلغ على الأسطر بنسبة صافيها، والفرق الناتج عن التقريب على آخر سطر (فيتطابق المجموع).</summary>
    public static IEnumerable<EntryDraft> Spread(
        IReadOnlyList<WeightedLine> lines, decimal amount, ProfitComponent component, string basis, string? refs, bool isEstimate = false)
    {
        var parts = Allocate(lines.Select(l => l.Net).ToList(), amount);
        for (var i = 0; i < parts.Length; i++)
        {
            var l = lines[i];
            yield return new EntryDraft(component, -parts[i], l.ProductId, l.ProductName, l.Category, 0, basis, refs, isEstimate);
        }
    }

    /// <summary>
    /// التكلفة المتغيرة لمحطة بلا بيانات تتبع (يوم مستورد بلا رحلة): وقود وإهلاك ووقت بمتوسطات المعاملات، معلّمة تقديراً.
    /// </summary>
    public static IReadOnlyList<(ProfitComponent Component, decimal Amount, string Basis)> UntrackedStop(ParameterSet p)
    {
        var km = p[CostKeys.EstimatedVisitKm];
        var minutes = p[CostKeys.EstimatedVisitMinutes];
        return
        [
            (ProfitComponent.Fuel, km * p[CostKeys.FuelConsumption] / 100 * p[CostKeys.FuelPrice], $"تقدير: {N(km)} كم × {N(p[CostKeys.FuelConsumption])} لتر/100 كم × {N(p[CostKeys.FuelPrice])} (لا تتبع لهذا اليوم)"),
            (ProfitComponent.Depreciation, km * p[CostKeys.Depreciation], $"تقدير: {N(km)} كم × {N(p[CostKeys.Depreciation])} للكيلومتر (لا تتبع لهذا اليوم)"),
            (ProfitComponent.TimeCost, minutes / 60 * p[CostKeys.HourCost], $"تقدير: {N(minutes)} دقيقة × {N(p[CostKeys.HourCost])} للساعة (لا تتبع لهذا اليوم)"),
        ];
    }

    /// <summary>
    /// توزيع مبلغ على أوزان (صافي كل سطر): الحصص مقرّبة لخانتين، والفرق على آخر وزن فيتطابق المجموع تماماً.
    /// إن كانت الأوزان كلها صفراً تُقسم بالتساوي.
    /// </summary>
    public static decimal[] Allocate(IReadOnlyList<decimal> weights, decimal amount)
    {
        if (amount == 0 || weights.Count == 0)
        {
            return [];
        }

        var total = weights.Sum();
        var parts = new decimal[weights.Count];
        decimal used = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            parts[i] = i == weights.Count - 1
                ? amount - used
                : Money.Round(total == 0 ? amount / weights.Count : amount * weights[i] / total, Money.DisplayScale);
            used += parts[i];
        }

        return parts;
    }
}
