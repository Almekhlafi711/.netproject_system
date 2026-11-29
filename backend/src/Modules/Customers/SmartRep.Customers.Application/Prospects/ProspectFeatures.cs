using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

// ============================================================================
// العملاء المستهدفون (FR-03): المندوب يرفع ← مشرف أو مدير آخر يراجع (BR-02) ← عميل نشط أو رفض بسبب.
// ============================================================================

public sealed record ProspectResponse(
    Guid Id, string Name, CustomerSegment Segment, Guid BranchId, Guid? TerritoryId, string? TerritoryName,
    string? ContactPerson, string? Phone, string? City, string? Address, decimal? Latitude, decimal? Longitude,
    decimal? EstimatedMonthlyPurchases, string? Notes,
    Guid SubmittedById, string SubmittedByName, DateTime SubmittedAtUtc,
    ProspectStatus Status, string? ReviewedByName, DateTime? ReviewedAtUtc, string? ReviewNote, Guid? CustomerId,
    bool CanReview);

public sealed record ProspectCounts(int Pending, int Approved, int Rejected);

public sealed record GetProspectsQuery(PageRequest Page, ProspectStatus? Status) : IQuery<PagedResult<ProspectResponse>>;

internal sealed class GetProspectsHandler(ICustomersDbContext db, ICurrentUser currentUser, IOrganizationDirectory organization)
    : IQueryHandler<GetProspectsQuery, PagedResult<ProspectResponse>>
{
    public async Task<Result<PagedResult<ProspectResponse>>> Handle(GetProspectsQuery query, CancellationToken cancellationToken)
    {
        var prospects = db.TargetCustomers.AsNoTracking();
        if (query.Status is { } status)
        {
            prospects = prospects.Where(p => p.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            prospects = prospects.Where(p => p.Name.Contains(term) || p.SubmittedByName.Contains(term));
        }

        var total = await prospects.CountAsync(cancellationToken);
        var rows = await prospects
            .OrderBy(p => p.Status == ProspectStatus.Pending ? 0 : 1).ThenByDescending(p => p.SubmittedAtUtc) // المعلّق أولاً (الحالة نص فترتيبها أبجدي)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .ToListAsync(cancellationToken);

        var names = await organization.GetNamesAsync(
            rows.Where(r => r.TerritoryId.HasValue).Select(r => r.TerritoryId!.Value).Distinct().ToList(), cancellationToken);
        var canReview = currentUser.HasPermission(Permissions.Customers.ProspectReview);

        var items = rows.Select(p => new ProspectResponse(
            p.Id, p.Name, p.Segment, p.BranchId, p.TerritoryId, p.TerritoryId is { } t ? names.GetValueOrDefault(t) : null,
            p.ContactPerson, p.Phone, p.City, p.Address, p.Latitude, p.Longitude, p.EstimatedMonthlyPurchases, p.Notes,
            p.SubmittedById, p.SubmittedByName, p.SubmittedAtUtc, p.Status, p.ReviewedByName, p.ReviewedAtUtc, p.ReviewNote, p.CustomerId,
            canReview && p.Status == ProspectStatus.Pending && p.SubmittedById != currentUser.UserId)).ToList();

        return new PagedResult<ProspectResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}

public sealed record GetProspectCountsQuery : IQuery<ProspectCounts>;

internal sealed class GetProspectCountsHandler(ICustomersDbContext db) : IQueryHandler<GetProspectCountsQuery, ProspectCounts>
{
    public async Task<Result<ProspectCounts>> Handle(GetProspectCountsQuery query, CancellationToken cancellationToken)
    {
        var counts = await db.TargetCustomers.AsNoTracking()
            .GroupBy(p => p.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return new ProspectCounts(
            counts.GetValueOrDefault(ProspectStatus.Pending),
            counts.GetValueOrDefault(ProspectStatus.Approved),
            counts.GetValueOrDefault(ProspectStatus.Rejected));
    }
}

// ---------------------------------------------------------------------------

public sealed record SubmitProspectCommand(
    Guid? BranchId, Guid? TerritoryId, string Name, CustomerSegment Segment,
    string? ContactPerson, string? Phone, string? City, string? Address,
    decimal? Latitude, decimal? Longitude, decimal? EstimatedMonthlyPurchases, string? Notes) : ICommand<Guid>;

internal sealed class SubmitProspectValidator : AbstractValidator<SubmitProspectCommand>
{
    public SubmitProspectValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم العميل المستهدف مطلوب.").MaximumLength(200);
        RuleFor(c => c.Segment).IsInEnum();
        RuleFor(c => c.Phone).MaximumLength(30).Matches(@"^[0-9+\-\s]*$").WithMessage("رقم الهاتف يقبل الأرقام و+ و- فقط.");
        RuleFor(c => c.ContactPerson).MaximumLength(120);
        RuleFor(c => c.City).MaximumLength(80);
        RuleFor(c => c.Address).MaximumLength(300);
        RuleFor(c => c.Latitude).InclusiveBetween(-90, 90);
        RuleFor(c => c.Longitude).InclusiveBetween(-180, 180);
        RuleFor(c => c.EstimatedMonthlyPurchases).GreaterThanOrEqualTo(0);
        RuleFor(c => c.Notes).MaximumLength(1000);
    }
}

internal sealed class SubmitProspectHandler(ICustomersDbContext db, ICurrentUser currentUser, Placement placement, TimeProvider time)
    : ICommandHandler<SubmitProspectCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SubmitProspectCommand command, CancellationToken cancellationToken)
    {
        var branch = await placement.ResolveAsync(command.BranchId, command.TerritoryId, cancellationToken);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var submitter = new RepInfo(currentUser.UserId, Actor.NameOf(currentUser), currentUser.Scope.TeamId);
        var prospect = TargetCustomer.Submit(
            branch.Value.CompanyId, branch.Value.Id, command.TerritoryId, command.Name, command.Segment,
            command.ContactPerson, command.Phone, command.City, command.Address, command.Latitude, command.Longitude,
            command.EstimatedMonthlyPurchases, command.Notes, submitter, time.GetUtcNow().UtcDateTime);

        db.TargetCustomers.Add(prospect);
        await db.SaveChangesAsync(cancellationToken);
        return prospect.Id;
    }
}

/// <summary>
/// اعتماد المستهدف وتحويله إلى عميل نشط بشروطه الائتمانية، مع إسناده اختيارياً للمندوب الذي رفعه
/// (من استقطب العميل أولى بخدمته). العملية كلها في معاملة واحدة: إما يُنشأ العميل ويُعلَّم المستهدف، أو لا شيء.
/// </summary>
public sealed record ApproveProspectCommand(
    Guid Id, decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, bool AssignToSubmitter, string? Note) : ICommand<Guid>;

internal sealed class ApproveProspectValidator : AbstractValidator<ApproveProspectCommand>
{
    public ApproveProspectValidator()
    {
        RuleFor(c => c.CreditLimit).GreaterThanOrEqualTo(0).WithMessage("الحد الائتماني لا يكون سالباً.");
        RuleFor(c => c.PaymentTermDays).InclusiveBetween(0, 365).WithMessage("أجل السداد بين 0 و365 يوماً.");
        RuleFor(c => c.Note).MaximumLength(500);
    }
}

internal sealed class ApproveProspectHandler(
    ICustomersDbContext db, ICurrentUser currentUser, RepLookup reps, ICatalogDirectory catalog, ICodeGenerator codes, TimeProvider time)
    : ICommandHandler<ApproveProspectCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ApproveProspectCommand command, CancellationToken cancellationToken)
    {
        var prospect = await db.TargetCustomers.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (prospect is null)
        {
            return CustomersErrors.ProspectNotFound;
        }

        // BR-02 أولاً، قبل إنشاء أي شيء
        var reviewable = prospect.EnsureReviewable(currentUser.UserId);
        if (reviewable.IsFailure)
        {
            return reviewable.Error;
        }

        if (command.PriceListId is { } priceListId && await catalog.GetPriceListAsync(priceListId, cancellationToken) is not { IsActive: true })
        {
            return CustomersErrors.PriceListNotFound;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var code = await codes.NextAsync(prospect.CompanyId, "C", 5, cancellationToken);
        var customer = Customer.Create(prospect.CompanyId, prospect.BranchId, code, prospect.ToProfile(),
            command.CreditLimit, command.PaymentTermDays, command.PriceListId, prospect.Id);

        if (command.AssignToSubmitter)
        {
            // يُسند للمندوب الرافع فقط إن كان مندوب مبيعات نشطاً في الفرع؛ وإلا يبقى العميل بلا إسناد
            var rep = await reps.FindAsync(prospect.SubmittedById, prospect.BranchId, cancellationToken);
            if (rep.IsSuccess)
            {
                customer.AssignTo(rep.Value, DateOnly.FromDateTime(now), now, "من استقطب العميل يخدمه",
                    DebtResponsibility.PreviousRep, currentUser.UserId, Actor.NameOf(currentUser));
            }
        }

        var approved = prospect.Approve(currentUser.UserId, Actor.NameOf(currentUser), customer.Id, command.Note, now);
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }
}

public sealed record RejectProspectCommand(Guid Id, string Reason) : ICommand;

internal sealed class RejectProspectValidator : AbstractValidator<RejectProspectCommand>
{
    public RejectProspectValidator() =>
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب الرفض مطلوب.").MaximumLength(500);
}

internal sealed class RejectProspectHandler(ICustomersDbContext db, ICurrentUser currentUser, TimeProvider time) : ICommandHandler<RejectProspectCommand>
{
    public async Task<Result> Handle(RejectProspectCommand command, CancellationToken cancellationToken)
    {
        var prospect = await db.TargetCustomers.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (prospect is null)
        {
            return Result.Failure(CustomersErrors.ProspectNotFound);
        }

        var result = prospect.Reject(currentUser.UserId, Actor.NameOf(currentUser), command.Reason, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
