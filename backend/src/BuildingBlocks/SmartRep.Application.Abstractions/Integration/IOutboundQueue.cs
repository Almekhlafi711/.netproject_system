namespace SmartRep.Application.Abstractions.Integration;

/// <summary>
/// مستند مملوك للمنصة يُرسل إلى نظام الشركة (فاتورة، سند، مرتجع، حركة مخزون، مصروف...). تبني الوحدة المالكة الحمولة
/// كاملة لأنها تعرف مستندها، ووحدة التكامل تتولى الإرسال والإعادة وحفظ المرجع العائد.
/// </summary>
/// <param name="CompanyId">الشركة المالكة للمستند.</param>
/// <param name="TargetSystem">النظام المستقبل (أحد <c>SourceSystems</c>).</param>
/// <param name="Path">مسار المورد في عقد ذلك النظام، مثل <c>invoices</c>.</param>
/// <param name="DocumentType">نوع المستند كما يُعرض للمسؤول، مثل <c>Invoice</c>.</param>
/// <param name="DocumentId">معرّف المستند عندنا، وهو نفسه مفتاح منع التكرار في نظام الشركة.</param>
/// <param name="DocumentNumber">رقم المستند الرسمي للعرض والبحث.</param>
/// <param name="Payload">الحمولة بصيغة العقد، تُسلسل JSON كما هي.</param>
public sealed record OutboundRequest(
    Guid CompanyId, string TargetSystem, string Path, string DocumentType, Guid DocumentId, string DocumentNumber, object Payload);

/// <summary>
/// طابور الإرسال إلى أنظمة الشركة. الإضافة آمنة للتكرار: المستند نفسه (النظام + النوع + المعرّف) يُضاف مرة واحدة مهما
/// تكرر الحدث، فتُستدعى من معالجات أحداث الـ Outbox التي قد تُعاد عند الفشل.
/// </summary>
public interface IOutboundQueue
{
    Task EnqueueAsync(OutboundRequest request, CancellationToken cancellationToken);
}
