using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Integration.Domain.Sync;

/// <summary>
/// سجل وارد رفضت الوحدة المالكة تطبيقه، وسببه (مثل: عميل يشير إلى فرع لم يُزامَن بعد). يبقى ظاهراً للمسؤول، ويُعاد
/// السجل نفسه تلقائياً في التشغيل التالي لأن نقطة المزامنة لا تتجاوزه.
/// </summary>
[NotAudited("سجل تقني لما فشل تطبيقه من المزامنة")]
public sealed class SyncRecordError : Entity
{
    public const int ReasonMaxLength = 500;

    private SyncRecordError(Guid id)
        : base(id)
    {
    }

    private SyncRecordError()
    {
    }

    /// <summary>التشغيل الذي وقع فيه الخطأ.</summary>
    public Guid RunId { get; private set; }

    public Guid CompanyId { get; private set; }

    /// <summary>اسم مسار المزامنة.</summary>
    public string Feed { get; private set; } = null!;

    /// <summary>معرّف السجل في نظام الشركة.</summary>
    public string ExternalId { get; private set; } = null!;

    /// <summary>سبب الرفض بالعربية.</summary>
    public string Reason { get; private set; } = null!;

    /// <summary>وقت تعديل السجل في المصدر (UTC).</summary>
    public DateTime SourceModifiedAtUtc { get; private set; }

    /// <summary>وقت تسجيل الخطأ (UTC).</summary>
    public DateTime OccurredAtUtc { get; private set; }

    public static SyncRecordError Create(Guid runId, Guid companyId, string feed, string externalId, string reason, DateTime sourceModifiedAtUtc, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            RunId = runId,
            CompanyId = companyId,
            Feed = feed,
            ExternalId = externalId.Length > ExternalOwnership.ExternalIdMaxLength
                ? externalId[..ExternalOwnership.ExternalIdMaxLength]
                : externalId,
            Reason = reason.Length > ReasonMaxLength ? reason[..ReasonMaxLength] : reason,
            SourceModifiedAtUtc = sourceModifiedAtUtc,
            OccurredAtUtc = nowUtc,
        };
}
