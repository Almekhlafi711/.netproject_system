using System.Globalization;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Inventory.Application.Variances;

/// <summary>يقرأ حدود التسامح الأربعة بقيمها ووقت آخر تعديل لكل منها (إصدارها)، لتُحفظ مع التقييم (D5.4).</summary>
public sealed class TolerancePolicyReader(IPolicyProvider policies)
{
    public async Task<TolerancePolicy> ReadAsync(CancellationToken cancellationToken) => new(
        await ValueAsync(PolicyKeys.ReceiptTolerancePercent, cancellationToken),
        await ValueAsync(PolicyKeys.ReceiptToleranceMaxValue, cancellationToken),
        await ValueAsync(PolicyKeys.ReceiptToleranceDocumentMaxValue, cancellationToken),
        await ValueAsync(PolicyKeys.ReceiptToleranceDailyMaxValue, cancellationToken));

    // سياسة غائبة أو تالفة تُعامل صفراً: لا تسوية آلية إلا بحد مضبوط صراحة
    private async Task<PolicyValue> ValueAsync(string key, CancellationToken cancellationToken)
    {
        var reading = await policies.ReadAsync(key, cancellationToken);
        var value = decimal.TryParse(reading.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? Math.Max(0, parsed) : 0;
        return new PolicyValue(key, value, reading.ModifiedAtUtc);
    }
}
