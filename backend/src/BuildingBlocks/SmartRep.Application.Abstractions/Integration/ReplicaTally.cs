using SmartRep.SharedKernel.Domain;

namespace SmartRep.Application.Abstractions.Integration;

/// <summary>عدّاد تستخدمه الوحدات أثناء تطبيق الدفعة، ثم تحوّله إلى <see cref="ReplicaApplyResult"/>.</summary>
public sealed class ReplicaTally
{
    private readonly List<ReplicaRecordError> _errors = [];

    public int Created { get; private set; }

    public int Updated { get; private set; }

    public int Deactivated { get; private set; }

    public int Unchanged { get; private set; }

    public void RecordCreated() => Created++;

    public void RecordUpdated() => Updated++;

    public void RecordDeactivated() => Deactivated++;

    public void RecordUnchanged() => Unchanged++;

    /// <summary>يعدّ أثر تطبيق نسخة على سجل قائم (إعادة التفعيل تحديث).</summary>
    public void Record(SourceChange change)
    {
        switch (change)
        {
            case SourceChange.Unchanged:
                Unchanged++;
                break;
            case SourceChange.Deactivated:
                Deactivated++;
                break;
            default:
                Updated++;
                break;
        }
    }

    public void RecordError(string externalId, string reason) => _errors.Add(new ReplicaRecordError(externalId, reason));

    public ReplicaApplyResult ToResult() => new(Created, Updated, Deactivated, Unchanged, _errors.ToList());
}
