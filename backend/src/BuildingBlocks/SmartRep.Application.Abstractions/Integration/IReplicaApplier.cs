using SmartRep.SharedKernel.Domain;

namespace SmartRep.Application.Abstractions.Integration;

/// <summary>
/// منفذ تطبيق المزامنة الواردة: تنفّذه الوحدة المالكة لنسخة البيانات (مثل وحدة العملاء لنسخة العملاء)، وتستدعيه وحدة
/// التكامل بدفعات. على كل تنفيذ أن يكون:
///  - <b>آمناً للتكرار:</b> الدفعة نفسها مرتين تعطي النتيجة نفسها (التحديث بالمعرّف الخارجي، لا الإضافة العمياء).
///  - <b>محافظاً على الحقول المحلية:</b> لا يمس ما تملكه المنصة (مثل النطاق الجغرافي للعميل أو إسناده لمندوب).
///  - <b>محترماً للترتيب:</b> لا يطبّق نسخة أقدم من المحفوظة (<c>ExternalOwnership.IsNewer</c>).
///  - <b>معزولاً عن فشل سجل واحد:</b> السجل المخالف يُعاد في الأخطاء ولا يُسقط الدفعة.
///  - <b>متجاوزاً لمرشحات النطاق:</b> المزامنة تعمل بلا مستخدم، فالبحث يكون بالشركة والمعرّف الخارجي صراحةً.
/// يحفظ التنفيذ تغييراته بنفسه في سياق بيانات وحدته، داخل معاملة واحدة للدفعة.
/// </summary>
public interface IReplicaApplier<in TRecord>
    where TRecord : ExternalRecord
{
    Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<TRecord> records, ReplicaContext context, CancellationToken cancellationToken);
}

/// <summary>سياق الدفعة: الشركة التي تُزامَن، والنظام المصدر، ووقت التطبيق الموحد لكل سجلات الدفعة.</summary>
public sealed record ReplicaContext(Guid CompanyId, string SourceSystem, DateTime NowUtc);

/// <summary>سجل لم يُطبَّق وسببه بالعربية (يظهر في سجل أخطاء المزامنة للمسؤول).</summary>
public sealed record ReplicaRecordError(string ExternalId, string Reason);

/// <summary>نتيجة تطبيق دفعة.</summary>
public sealed record ReplicaApplyResult(int Created, int Updated, int Deactivated, int Unchanged, IReadOnlyList<ReplicaRecordError> Errors)
{
    public static ReplicaApplyResult Empty { get; } = new(0, 0, 0, 0, []);
}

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
