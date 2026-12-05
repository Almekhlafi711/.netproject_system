using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// العهد

public sealed record CustodyView(
    Guid Id, string Number, Guid HolderId, string HolderName, CustodyKind Kind, string Title, string? Description, decimal Amount, string RequestedByName,
    DateTime RequestedAtUtc, CustodyStatus Status, string? ApprovedByName, DateTime? ApprovedAtUtc, string? DeliveredByName, DateTime? DeliveredAtUtc,
    bool HasDeliveryAttachment, string? SettledByName, DateTime? SettledAtUtc, decimal? SettledAmount, string? SettlementNote, bool HasSettlementAttachment,
    string? RejectReason, bool CanManage);

public sealed record GetCustodiesQuery(CustodyStatus? Status) : IQuery<IReadOnlyList<CustodyView>>;

internal sealed class GetCustodiesHandler(IFieldDbContext db, ICurrentUser user) : IQueryHandler<GetCustodiesQuery, IReadOnlyList<CustodyView>>
{
    public async Task<Result<IReadOnlyList<CustodyView>>> Handle(GetCustodiesQuery query, CancellationToken cancellationToken)
    {
        var custodies = db.Custodies.AsNoTracking();
        if (query.Status is { } status)
        {
            custodies = custodies.Where(c => c.Status == status);
        }

        var canManage = user.HasPermission(Permissions.Field.CustodyManage);
        var rows = await custodies.OrderByDescending(c => c.RequestedAtUtc).Take(300).ToListAsync(cancellationToken);
        return rows.Select(c => new CustodyView(
            c.Id, c.Number, c.HolderId, c.HolderName, c.Kind, c.Title, c.Description, c.Amount, c.RequestedByName, c.RequestedAtUtc, c.Status, c.ApprovedByName,
            c.ApprovedAtUtc, c.DeliveredByName, c.DeliveredAtUtc, c.DeliveryAttachment is not null, c.SettledByName, c.SettledAtUtc, c.SettledAmount,
            c.SettlementNote, c.SettlementAttachment is not null, c.RejectReason, canManage)).ToList();
    }
}
