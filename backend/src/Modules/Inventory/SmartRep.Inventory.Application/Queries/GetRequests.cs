using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

public sealed record RequestResponse(
    Guid Id, string Number, RequestStatus Status, Guid RepId, string RepName, string VanName, Guid WarehouseId, string WarehouseName, DateOnly NeededFor,
    DateTime CreatedAtUtc, string? Notes, string? RejectReason, string? HandledByName, DateTime? HandledAtUtc, Guid? TransferId, [property: CostData] decimal Value,
    IReadOnlyList<DocLine> Lines);

public sealed record GetRequestsQuery(RequestStatus? Status) : IQuery<IReadOnlyList<RequestResponse>>;

internal sealed class GetRequestsHandler(IInventoryDbContext db) : IQueryHandler<GetRequestsQuery, IReadOnlyList<RequestResponse>>
{
    public async Task<Result<IReadOnlyList<RequestResponse>>> Handle(GetRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = db.Requests.AsNoTracking().Include(r => r.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            requests = requests.Where(r => r.Status == status);
        }

        var rows = await requests.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAtUtc).Take(200).ToListAsync(cancellationToken);
        return rows.Select(r => new RequestResponse(
            r.Id, r.Number, r.Status, r.RepId, r.RepName, r.VanName, r.WarehouseId, r.WarehouseName, r.NeededFor, r.CreatedAtUtc, r.Notes, r.RejectReason,
            r.HandledByName, r.HandledAtUtc, r.TransferId, Math.Round(r.Lines.Sum(l => l.Quantity * l.UnitCost), 0),
            r.Lines.Select(l => new DocLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, null, l.UnitCost, null, null)).ToList()))
            .ToList();
    }
}
