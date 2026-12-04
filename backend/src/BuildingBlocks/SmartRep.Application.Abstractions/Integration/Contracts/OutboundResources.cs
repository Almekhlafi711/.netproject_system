using SmartRep.SharedKernel.Integration;

namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>مورد إرسال في عقد التكامل v1: النظام المستقبل، ومسار المورد فيه، ونوع الحمولة التي ترسلها المنصة.</summary>
public sealed record OutboundResource(string System, string Path, Type PayloadType)
{
    /// <summary>الاسم الثابت، مثل <c>crm.customer-requests</c>.</summary>
    public string Name => $"{System}.{Path}";
}

/// <summary>
/// كل موارد الإرسال في عقد v1، كما <c>SyncFeedCatalog</c> لموارد القراءة. الوحدة المالكة ترسل بها عبر
/// <see cref="IOutboundQueue"/>، واختبارات التوافق والعقد المنشور تجري عليها كلها، فمورد جديد يدخلها تلقائياً.
/// </summary>
public static class OutboundResources
{
    /// <summary>طلب إنشاء عميل من مستهدف معتمد (ADR-0009، القرار 7).</summary>
    public static readonly OutboundResource CustomerRequests = new(SourceSystems.Crm, "customer-requests", typeof(CustomerCreationRequest));

    public static IReadOnlyList<OutboundResource> All { get; } = [CustomerRequests];
}
