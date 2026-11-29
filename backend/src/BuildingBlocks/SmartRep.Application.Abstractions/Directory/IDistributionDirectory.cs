using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>حقائق مستندات قناة الشركاء المرحّلة، بنفس شكل أحداثها (للاحتساب الأولي للربحية).</summary>
public sealed record ChannelFacts(
    IReadOnlyList<PartnerOrderPostedEvent> Orders,
    IReadOnlyList<PartnerReturnPostedEvent> Returns,
    IReadOnlyList<CollectionPostedEvent> Collections,
    IReadOnlyList<ShipmentRecordedEvent> Shipments,
    IReadOnlyList<PromotionRecordedEvent> Promotions);

/// <summary>دليل قناة الموزعين والوكلاء للوحدات الأخرى. تنفّذه وحدة التوزيع، بلا مرشح نطاق (يستدعيه الاحتساب الأولي في الخلفية).</summary>
public interface IDistributionDirectory
{
    Task<ChannelFacts> GetFactsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>طلبيات الشركاء المرحّلة التي عليها رصيد (لتحميل تكلفة التأخر يومياً).</summary>
    Task<IReadOnlyList<OpenCreditDocument>> GetOpenCreditDocumentsAsync(Guid companyId, CancellationToken cancellationToken);
}
