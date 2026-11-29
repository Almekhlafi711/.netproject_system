using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Domain.Prospects;

public enum ProspectStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>
/// العميل المستهدف (FR-03): يرفعه المندوب من الميدان، فيراجعه مشرف أو مدير آخر (BR-02)
/// فيحوّله إلى عميل نشط أو يرفضه بسبب. لا يُحذف بعد المراجعة: يبقى سجلاً لنشاط المندوب في استقطاب العملاء.
/// </summary>
public sealed class TargetCustomer : AuditableAggregateRoot
{
    private TargetCustomer(Guid id)
        : base(id)
    {
    }

    private TargetCustomer()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid? TerritoryId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>الشريحة المقترحة للعميل المستهدف.</summary>
    public CustomerSegment Segment { get; private set; }

    public string? ContactPerson { get; private set; }

    public string? Phone { get; private set; }

    public string? City { get; private set; }

    public string? Address { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    /// <summary>تقدير المندوب لمشتريات العميل الشهرية، يساعد المراجع على تقدير الحد الائتماني.</summary>
    public decimal? EstimatedMonthlyPurchases { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>المندوب الذي اقترح العميل المستهدف.</summary>
    public Guid SubmittedById { get; private set; }

    /// <summary>اسم المندوب المقترح (نسخة للعرض).</summary>
    public string SubmittedByName { get; private set; } = null!;

    /// <summary>فريق المندوب المقترح؛ يحدد المشرف الذي يراجع الطلب.</summary>
    public Guid? SubmittedByTeamId { get; private set; }

    public DateTime SubmittedAtUtc { get; private set; }

    public ProspectStatus Status { get; private set; }

    public Guid? ReviewedById { get; private set; }

    public string? ReviewedByName { get; private set; }

    public DateTime? ReviewedAtUtc { get; private set; }

    public string? ReviewNote { get; private set; }

    /// <summary>العميل الذي نتج عن الاعتماد.</summary>
    public Guid? CustomerId { get; private set; }

    public static TargetCustomer Submit(
        Guid companyId, Guid branchId, Guid? territoryId, string name, CustomerSegment segment,
        string? contactPerson, string? phone, string? city, string? address, decimal? latitude, decimal? longitude,
        decimal? estimatedMonthlyPurchases, string? notes, RepInfo submittedBy, DateTime nowUtc) =>
        new(SequentialGuid.New())
        {
            CompanyId = companyId,
            BranchId = branchId,
            TerritoryId = territoryId,
            Name = name.Trim(),
            Segment = segment,
            ContactPerson = contactPerson?.Trim(),
            Phone = phone?.Trim(),
            City = city?.Trim(),
            Address = address?.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            EstimatedMonthlyPurchases = estimatedMonthlyPurchases,
            Notes = notes?.Trim(),
            SubmittedById = submittedBy.UserId,
            SubmittedByName = submittedBy.Name,
            SubmittedByTeamId = submittedBy.TeamId,
            SubmittedAtUtc = nowUtc,
            Status = ProspectStatus.Pending,
        };

    /// <summary>الاعتماد: يتحقق من فصل المهام قبل أي شيء، ثم يربط العميل الناتج.</summary>
    public Result Approve(Guid reviewerId, string reviewerName, Guid customerId, string? note, DateTime nowUtc)
    {
        var check = EnsureReviewable(reviewerId);
        if (check.IsFailure)
        {
            return check;
        }

        Status = ProspectStatus.Approved;
        CustomerId = customerId;
        Stamp(reviewerId, reviewerName, note, nowUtc);
        return Result.Success();
    }

    public Result Reject(Guid reviewerId, string reviewerName, string reason, DateTime nowUtc)
    {
        var check = EnsureReviewable(reviewerId);
        if (check.IsFailure)
        {
            return check;
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(CustomersErrors.RejectReasonRequired);
        }

        Status = ProspectStatus.Rejected;
        Stamp(reviewerId, reviewerName, reason, nowUtc);
        return Result.Success();
    }

    /// <summary>BR-02: لا يراجع المستخدم ما رفعه بنفسه، ولا يُراجَع الطلب مرتين.</summary>
    public Result EnsureReviewable(Guid reviewerId)
    {
        if (Status != ProspectStatus.Pending)
        {
            return Result.Failure(CustomersErrors.ProspectAlreadyReviewed);
        }

        return reviewerId == SubmittedById ? Result.Failure(CustomersErrors.SelfReview) : Result.Success();
    }

    public CustomerProfile ToProfile() => new(
        Name, LegalName: null, Segment, TerritoryId, ContactPerson, Phone, City, Address, Latitude, Longitude,
        GeofenceMeters: null, TaxNumber: null, CommercialRegister: null, Notes);

    private void Stamp(Guid reviewerId, string reviewerName, string? note, DateTime nowUtc)
    {
        ReviewedById = reviewerId;
        ReviewedByName = reviewerName;
        ReviewedAtUtc = nowUtc;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
