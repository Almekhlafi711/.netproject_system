using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Integration;

/// <summary>ما آل إليه سجل من الدفعة: الكيان، وهل أُنشئ الآن، وأثر التطبيق عليه.</summary>
public readonly record struct ReplicaOutcome<T>(T Entity, bool Created, SourceChange Change);

/// <summary>
/// نمط النسخ (ADR-0007، ADR-0009) لسجل واحد في الدفعة، مشترك بين الوحدات المالكة للنسخ: يُطابق الكيان بمعرّفه الخارجي، وإلا
/// الكيان المحلي غير المربوط بالرمز نفسه فيُربط ويبقى معرّفه وتاريخه (لا فقد بيانات)، وإلا يُنشأ. والرمز المستخدم لكيان آخر
/// خطأ في السجل لا في الدفعة. على المستدعي إضافة الكيان المنشأ إلى سياق بياناته (<see cref="ReplicaOutcome{T}.Created"/>).
/// </summary>
public static class ReplicaBatch
{
    /// <param name="tally">عدّاد الدفعة، وفيه سبب السجل الذي لم يُطبَّق.</param>
    /// <param name="known">الكيانات المحمّلة للدفعة (بمعرّفاتها الخارجية أو رموزها)؛ يُضاف إليها ما يُنشأ.</param>
    /// <param name="record">السجل الوارد.</param>
    /// <param name="code">رمز السجل بعد تطبيعه، كما يُحفظ في الكيان.</param>
    /// <param name="codeOf">رمز الكيان.</param>
    /// <param name="context">سياق الدفعة (النظام المصدر).</param>
    /// <param name="create">إنشاء الكيان من السجل.</param>
    /// <param name="apply">تطبيق السجل على كيان قائم.</param>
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
            tally.RecordError(record.ExternalId, $"الرمز «{code}» لسجل آخر مربوط بالـ ERP.");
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
