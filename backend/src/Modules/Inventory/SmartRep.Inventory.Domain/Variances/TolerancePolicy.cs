namespace SmartRep.Inventory.Domain.Variances;

/// <summary>حدود التسامح الأربعة (D5.4 المعدَّل، القرار 3)، افتراضها صفر.</summary>
public sealed record TolerancePolicy(PolicyValue Percent, PolicyValue LineMaxValue, PolicyValue DocumentMaxValue, PolicyValue DailyMaxValue);
