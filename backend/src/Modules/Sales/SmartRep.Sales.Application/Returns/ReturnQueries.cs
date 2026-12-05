using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Returns;

public sealed record ReturnLineView(Guid ProductId, string Code, string Name, string Unit, decimal Quantity, ItemCondition Condition, decimal UnitPrice, decimal Amount, [property: CostData] decimal CostAmount);

public sealed record ReturnRow(
    Guid Id, string? Number, ReturnStatus Status, Guid InvoiceId, string InvoiceNumber, Guid CustomerId, string CustomerName, string RepName, string Reason,
    decimal Total, [property: CostData] decimal CostAmount, decimal SoundAmount, decimal DamagedAmount, DateTime RequestedAtUtc, string? DecidedByName, DateTime? DecidedAtUtc,
    string? DecisionNote, decimal AppliedToInvoice, decimal CreditNoteAmount, bool CanDecide, IReadOnlyList<ReturnLineView> Lines);

public sealed record GetReturnsQuery(ReturnStatus? Status, Guid? InvoiceId) : IQuery<IReadOnlyList<ReturnRow>>;

internal sealed class GetReturnsHandler(ISalesDbContext db, SalesAccess access) : IQueryHandler<GetReturnsQuery, IReadOnlyList<ReturnRow>>
{
    public async Task<Result<IReadOnlyList<ReturnRow>>> Handle(GetReturnsQuery query, CancellationToken cancellationToken)
    {
        var returns = db.Returns.AsNoTracking().Include(r => r.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            returns = returns.Where(r => r.Status == status);
        }

        if (query.InvoiceId is { } invoice)
        {
            returns = returns.Where(r => r.InvoiceId == invoice);
        }

        var list = await returns.OrderByDescending(r => r.RequestedAtUtc).Take(200).ToListAsync(cancellationToken);
        var me = access.UserId;
        var canDecide = access.CanDecide;
        return list.Select(r => new ReturnRow(
            r.Id, r.Number, r.Status, r.InvoiceId, r.InvoiceNumber, r.CustomerId, r.CustomerName, r.RepName, r.Reason, r.Total, r.CostAmount,
            r.Lines.Where(l => l.Condition == ItemCondition.Sound).Sum(l => l.Amount), r.Lines.Where(l => l.Condition == ItemCondition.Damaged).Sum(l => l.Amount),
            r.RequestedAtUtc, r.DecidedByName, r.DecidedAtUtc, r.DecisionNote, r.AppliedToInvoice, r.CreditNoteAmount,
            canDecide && r.Status == ReturnStatus.PendingApproval && r.RepId != me && r.CreatedBy != me,
            r.Lines.Select(l => new ReturnLineView(l.ProductId, l.ProductCode, l.ProductName, l.Unit, l.Quantity, l.Condition, l.UnitPrice, l.Amount, l.CostAmount)).ToList()))
            .ToList();
    }
}
