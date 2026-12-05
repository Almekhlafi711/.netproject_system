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
