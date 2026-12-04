using SmartRep.Application.Abstractions.Integration;
using SmartRep.Catalog.Domain;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.Sync;

/// <summary>ما آل إليه سجل من الدفعة: الكيان، وهل أُنشئ الآن، وأثر التطبيق عليه.</summary>
internal readonly record struct ReplicaOutcome<T>(T Entity, bool Created, SourceChange Change);

/// <summary>
/// نمط النسخ (ADR-0007، ADR-0009) لسجل واحد في الدفعة: يُطابق الكيان بمعرّفه الخارجي، وإلا الكيان المحلي غير المربوط بالرمز
/// نفسه فيُربط ويبقى معرّفه وتاريخه (لا فقد بيانات)، وإلا يُنشأ. والرمز المستخدم لكيان آخر خطأ في السجل لا في الدفعة.
/// </summary>
internal static class ReplicaBatch
{
    /// <returns>ما آل إليه السجل، أو null إن لم يُطبَّق (والسبب في <paramref name="tally"/>).</returns>
    public static ReplicaOutcome<T>? ApplyOne<T>(
        this ReplicaTally tally,
        List<T> known,
        ExternalRecord record,
        string code,
        Func<T, string> codeOf,
        ReplicaContext context,
        Func<Result<T>> create,
        Func<T, Result<SourceChange>> apply)
        where T : class, IExternallyOwned
    {
        var entity = known.Find(e => e.ExternalId == record.ExternalId && e.SourceSystem == context.SourceSystem)
                     ?? known.Find(e => e.ExternalId is null && codeOf(e) == code);

        if (known.Exists(e => codeOf(e) == code && !ReferenceEquals(e, entity)))
        {
            tally.RecordError(record.ExternalId, CatalogErrors.CodeTaken(code).Message);
            return null;
        }

        if (entity is null)
        {
            var created = create();
            if (created.IsFailure)
            {
                tally.RecordError(record.ExternalId, created.Error.Message);
                return null;
            }

            known.Add(created.Value);
            tally.RecordCreated();
            return new ReplicaOutcome<T>(created.Value, Created: true, SourceChange.Updated);
        }

        var applied = apply(entity);
        if (applied.IsFailure)
        {
            tally.RecordError(record.ExternalId, applied.Error.Message);
            return null;
        }

        tally.Record(applied.Value);
        return new ReplicaOutcome<T>(entity, Created: false, applied.Value);
    }
}
