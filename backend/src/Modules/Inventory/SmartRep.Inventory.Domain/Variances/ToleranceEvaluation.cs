namespace SmartRep.Inventory.Domain.Variances;

/// <summary>
/// تقييم التسامح للمستند كاملاً (D5.4 المعدَّل، القراران 3 و4): كل شيء أو لا شيء. يُحسب أولاً دون السقف اليومي، فإن لم
/// يمنعه شيء قُرئ التراكمي اليومي تحت قفل المستلم واليوم وأُكمل به (<see cref="WithDaily"/>). يُحفظ كاملاً مع الحالة،
/// مؤهلاً كان أو لا: قيم السياسات وإصدارها، وحساب كل صنف، وأسباب المنع.
/// </summary>
public sealed record ToleranceEvaluation(
    TolerancePolicy Policy, bool Disputed, IReadOnlyList<ToleranceLineCheck> Lines, decimal DocumentValue, decimal? DailyUsedBefore,
    IReadOnlyList<ToleranceBlocker> Blockers)
{
    /// <summary>لا مانع إلا ما لم يُفحص بعد (السقف اليومي): يُقرأ التراكمي تحت القفل ويُكمل به.</summary>
    public bool NeedsDailyCheck => Blockers.Count == 0 && DailyUsedBefore is null;

    /// <summary>مؤهل للتسوية الآلية: فُحص السقف اليومي ولا مانع.</summary>
    public bool Eligible => Blockers.Count == 0 && DailyUsedBefore is not null;

    public static ToleranceEvaluation Evaluate(TolerancePolicy policy, IReadOnlyList<ToleranceLine> lines, bool disputed)
    {
        // تجميع سطور الصنف الواحد، والنقص والزيادة كل منهما على حدة دون مقاصة
        var checks = lines
            .GroupBy(l => l.ProductId)
            .Select(g =>
            {
                var dispatched = g.Sum(l => l.Dispatched);
                var reported = g.Sum(l => l.Reported);
                var shortage = Math.Max(0, dispatched - reported);
                var overage = Math.Max(0, reported - dispatched);
                var cost = g.Max(l => l.UnitCost);
                var percent = dispatched == 0 ? 100 : Math.Round((shortage + overage) * 100 / dispatched, 4);
                var value = (shortage + overage) * cost;
                return new ToleranceLineCheck(
                    g.Key, g.First().ProductName, dispatched, shortage, overage, percent, value, percent <= policy.Percent.Value, value <= policy.LineMaxValue.Value);
            })
            .Where(c => c.Shortage > 0 || c.Overage > 0)
            .ToList();

        var blockers = new List<ToleranceBlocker>();
        var varianceLines = lines.Where(l => l.Reported != l.Dispatched).ToList();
        if (checks.Any(c => c.Overage > 0))
        {
            blockers.Add(ToleranceBlocker.Overage);
        }

        if (varianceLines.Any(l => l.Reported < l.Dispatched && l.Reason is not (VarianceReason.Damaged or VarianceReason.Lost)))
        {
            blockers.Add(ToleranceBlocker.ReasonNotEligible);
        }

        if (varianceLines.Any(l => l.UnitCost <= 0))
        {
            blockers.Add(ToleranceBlocker.UnknownCost);
        }

        if (disputed)
        {
            blockers.Add(ToleranceBlocker.Disputed);
        }

        // الحدود الرقمية لا معنى لها إن منع المستند سبب نوعي: تُحسب وتُحفظ، ولا تُضاف أسباباً فوقه
        var documentValue = checks.Sum(c => c.Value);
        if (blockers.Count == 0)
        {
            if (checks.Any(c => !c.WithinPercent))
            {
                blockers.Add(ToleranceBlocker.LinePercent);
            }

            if (checks.Any(c => !c.WithinValue))
            {
                blockers.Add(ToleranceBlocker.LineValue);
            }

            if (documentValue > policy.DocumentMaxValue.Value)
            {
                blockers.Add(ToleranceBlocker.DocumentValue);
            }
        }

        return new ToleranceEvaluation(policy, disputed, checks, documentValue, null, blockers);
    }

    /// <summary>يكمل التقييم بالتراكمي اليومي للمستلم قبل هذا المستند (مقروءاً تحت القفل).</summary>
    public ToleranceEvaluation WithDaily(decimal usedBefore) => this with
    {
        DailyUsedBefore = usedBefore,
        Blockers = Blockers.Count == 0 && usedBefore + DocumentValue > Policy.DailyMaxValue.Value ? [ToleranceBlocker.DailyValue] : Blockers,
    };
}
