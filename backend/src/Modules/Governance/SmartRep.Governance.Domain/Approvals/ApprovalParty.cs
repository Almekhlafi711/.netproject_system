namespace SmartRep.Governance.Domain.Approvals;

/// <summary>
/// طرف في الواقعة التي يُطلب اعتمادها (D5.8، BR-02): المنشئ ومن سمّاه المستند معه (المرسل والمستلم في فرق الاستلام).
/// لا يقرر الطرف في الطلب، ولا يظهر له «بانتظار قراري»، ولا يُشعَر بانتظاره.
/// </summary>
public sealed class ApprovalParty
{
    internal ApprovalParty(Guid requestId, Guid userId)
    {
        RequestId = requestId;
        UserId = userId;
    }

    private ApprovalParty()
    {
    }

    public Guid RequestId { get; private set; }

    public Guid UserId { get; private set; }
}
