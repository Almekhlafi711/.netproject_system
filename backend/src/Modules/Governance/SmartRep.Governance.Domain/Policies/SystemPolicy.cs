using System.Globalization;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Governance.Domain.Policies;

/// <summary>
/// سياسة قابلة للتهيئة (FR-40): قيمة تشغيلية يضبطها المسؤول من الواجهة دون أي تعديل برمجي،
/// مثل مدة الخمول قبل إنهاء الجلسة، أو تكرار التقاط موقع GPS، أو هامش التسامح الجغرافي للزيارة.
/// </summary>
public sealed class SystemPolicy : AuditableAggregateRoot
{
    private SystemPolicy(Guid id, string key, string value, PolicyValueType valueType, string category, string description, decimal? minValue, decimal? maxValue)
        : base(id)
    {
        Key = key;
        Value = value;
        ValueType = valueType;
        Category = category;
        Description = description;
        MinValue = minValue;
        MaxValue = maxValue;
    }

    private SystemPolicy()
    {
    }

    public string Key { get; private set; } = null!;

    public string Value { get; private set; } = null!;

    /// <summary>نوع قيمة السياسة.</summary>
    public PolicyValueType ValueType { get; private set; }

    /// <summary>تصنيف للعرض في الواجهة: الأمان، التتبع، الاعتماد، التنبؤ...</summary>
    public string Category { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    /// <summary>حدود منطقية للقيمة الرقمية، تمنع ضبط قيمة تعطّل النظام (مثل تتبع كل ثانية).</summary>
    public decimal? MinValue { get; private set; }

    /// <summary>أعلى قيمة مسموحة للسياسة.</summary>
    public decimal? MaxValue { get; private set; }

    public static SystemPolicy Create(PolicyDefinition definition) =>
        new(SequentialGuid.New(), definition.Key, definition.DefaultValue, definition.ValueType, definition.Category,
            definition.Description, definition.MinValue, definition.MaxValue);

    /// <summary>تغيير القيمة بعد التحقق من نوعها وحدودها. التغيير يُسجَّل في سجل التدقيق تلقائياً.</summary>
    public Result ChangeValue(string newValue)
    {
        var valid = ValueType switch
        {
            PolicyValueType.WholeNumber => long.TryParse(newValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)
                                       && InRange(i),
            PolicyValueType.FractionalNumber => decimal.TryParse(newValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)
                                       && InRange(d),
            PolicyValueType.Boolean => bool.TryParse(newValue, out _),
            _ => newValue.Length <= 1000,
        };

        if (!valid)
        {
            return Result.Failure(GovernanceErrors.InvalidPolicyValue(Key, MinValue, MaxValue));
        }

        Value = newValue.Trim();
        return Result.Success();
    }

    private bool InRange(decimal value) =>
        (MinValue is null || value >= MinValue) && (MaxValue is null || value <= MaxValue);
}
