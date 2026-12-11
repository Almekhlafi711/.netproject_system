namespace SmartRep.Inventory.Domain.Variances;

/// <summary>قيمة سياسة كما قُرئت وقت التقييم، ووقت آخر تعديل لها (إصدارها، D5.4).</summary>
public sealed record PolicyValue(string Key, decimal Value, DateTime? ModifiedAtUtc);
