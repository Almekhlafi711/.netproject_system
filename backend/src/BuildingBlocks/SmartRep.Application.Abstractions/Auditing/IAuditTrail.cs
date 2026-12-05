namespace SmartRep.Application.Abstractions.Auditing;

/// <summary>
/// سطر تدقيق يُكتب صراحة لما لا يمر بالمعترض: الحذف أو التعديل المباشر في القاعدة (<c>ExecuteDelete</c>،
/// <c>ExecuteUpdate</c>). يُضاف إلى السياق نفسه ويُحفظ في معاملة التغيير، فلا يقع التغيير بلا سطره.
/// </summary>
public interface IAuditTrail
{
    /// <summary>سطر لعملية جماعية: الوحدة، ونوع الكيان، والفعل (<see cref="AuditActions"/>)، وتفاصيلها (العدد والشرط).</summary>
    AuditEntry Bulk(string module, string entityType, string action, IReadOnlyDictionary<string, object?> details);
}

/// <summary>أفعال سجل التدقيق.</summary>
public static class AuditActions
{
    public const string Insert = "Insert";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const string SoftDelete = "SoftDelete";

    /// <summary>حذف مباشر لعدة سطور بشرط (مدة الاحتفاظ مثلاً).</summary>
    public const string BulkDelete = "BulkDelete";
}
