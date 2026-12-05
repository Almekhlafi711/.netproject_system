using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Profitability.Domain.Ledger;

/// <summary>
/// علامة «عولجت العملية» (فاتورة أو مرتجع أو رحلة): تجعل معالجة الحدث متساوية الأثر،
/// فإعادة تشغيل الـ Outbox أو الاحتساب الأولي للتاريخ لا تكرر القيود.
/// </summary>
[NotAudited("علامة ترحيل مستند إلى دفتر الربحية، يكتبها المحرك")]
public sealed class ProfitPosting : Entity
{
    private ProfitPosting(Guid id)
        : base(id)
    {
    }

    private ProfitPosting()
    {
    }

    public string Kind { get; private set; } = null!;

    public Guid SourceId { get; private set; }

    public DateTime PostedAtUtc { get; private set; }

    public static ProfitPosting Of(string kind, Guid sourceId, DateTime nowUtc) =>
        new(SequentialGuid.New()) { Kind = kind, SourceId = sourceId, PostedAtUtc = nowUtc };
}
