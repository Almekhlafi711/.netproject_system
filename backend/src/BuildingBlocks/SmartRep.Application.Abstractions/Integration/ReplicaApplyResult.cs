namespace SmartRep.Application.Abstractions.Integration;

/// <summary>نتيجة تطبيق دفعة.</summary>
public sealed record ReplicaApplyResult(int Created, int Updated, int Deactivated, int Unchanged, IReadOnlyList<ReplicaRecordError> Errors)
{
    public static ReplicaApplyResult Empty { get; } = new(0, 0, 0, 0, []);
}
