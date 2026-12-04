using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

/// <summary>العملاء المستهدفون (FR-03): المندوب يرفع ← مشرف أو مدير آخر يراجع (BR-02) ← عميل نشط أو رفض بسبب.</summary>
public sealed record ProspectResponse(
    Guid Id, string Name, CustomerSegment Segment, Guid BranchId, Guid? TerritoryId, string? TerritoryName,
    string? ContactPerson, string? Phone, string? City, string? Address, decimal? Latitude, decimal? Longitude,
    decimal? EstimatedMonthlyPurchases, string? Notes,
    Guid SubmittedById, string SubmittedByName, DateTime SubmittedAtUtc,
    ProspectStatus Status, string? ReviewedByName, DateTime? ReviewedAtUtc, string? ReviewNote, Guid? CustomerId,
    bool CanReview);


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
