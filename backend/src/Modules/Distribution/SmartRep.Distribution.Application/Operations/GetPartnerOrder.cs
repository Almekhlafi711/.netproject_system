using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

public sealed record OrderLineView(
    Guid ProductId, string Code, string Name, string Category, string Unit, decimal Quantity, decimal ListPrice, decimal Gross, decimal TradeDiscount,
    decimal Net, decimal TaxRate, decimal Tax, decimal LineTotal, decimal ReturnedQuantity);

public sealed record DocLink(Guid Id, string Number, DateOnly Date, decimal Amount, string Kind, string? Detail);

public sealed record OrderDetail(
    Guid Id, string? Number, Guid PartnerId, string PartnerCode, string PartnerName, string PartnerKind, DateOnly OrderDate, DateOnly DueDate, int TermDays,
    decimal TradeDiscountPercent, string Status, decimal Gross, decimal TradeDiscount, decimal Net, decimal Tax, decimal Total, decimal Paid, decimal Returned,
    decimal Balance, decimal Exposure, string RecordedByName, string? DecidedByName, string? DecisionNote, string? Notes, DateTime? PostedAtUtc,
    IReadOnlyList<OrderLineView> Lines, IReadOnlyList<DocLink> Receipts, IReadOnlyList<DocLink> Returns, IReadOnlyList<DocLink> Shipments,
    [property: CostData] decimal? ExpectedNetProfit = null);

public sealed record GetPartnerOrderQuery(Guid Id) : IQuery<OrderDetail>;

/// <summary>أسماء طرق الدفع بالعربية للعرض.</summary>
public static class PaymentMethods
{
    public static string Name(string? method) => method switch
    {
        "Cash" => "نقداً",
        "Cheque" => "شيك",
        "BankTransfer" => "حوالة بنكية",
        _ => method ?? string.Empty,
    };
}

internal sealed class GetPartnerOrderHandler(IDistributionDbContext db) : IQueryHandler<GetPartnerOrderQuery, OrderDetail>
{
    public async Task<Result<OrderDetail>> Handle(GetPartnerOrderQuery query, CancellationToken cancellationToken)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (o is null)
        {
            return DistributionErrors.OrderNotFound;
        }

        var receipts = await (from a in db.Allocations.AsNoTracking()
                              join r in db.Receipts.AsNoTracking() on a.ReceiptId equals r.Id
                              where a.OrderId == o.Id
                              select new DocLink(r.Id, r.Number, r.ReceiptDate, a.Amount, "Receipt", r.Method)).ToListAsync(cancellationToken);
        receipts = receipts.Select(r => r with { Detail = PaymentMethods.Name(r.Detail) }).ToList();
        var returns = await db.Returns.AsNoTracking().Where(r => r.OrderId == o.Id)
            .Select(r => new DocLink(r.Id, r.Number, r.ReturnDate, r.Total, "Return", r.Reason)).ToListAsync(cancellationToken);
        var id = o.Id.ToString();
        var shipments = await db.Shipments.AsNoTracking().Where(s => s.OrderIds.Contains(id))
            .Select(s => new DocLink(s.Id, s.Number, s.ShipDate, s.Cost, "Shipment", s.Carrier)).ToListAsync(cancellationToken);

        return new OrderDetail(
            o.Id, o.Number, o.PartnerId, o.PartnerCode, o.PartnerName, o.PartnerKind, o.OrderDate, o.DueDate, o.TermDays, o.TradeDiscountPercent, o.Status.ToString(),
            o.Gross, o.TradeDiscount, o.Net, o.Tax, o.Total, o.Paid, o.Returned, o.Balance, o.ExposureAtCreation, o.RecordedByName, o.DecidedByName, o.DecisionNote,
            o.Notes, o.PostedAtUtc,
            o.Lines.OrderBy(l => l.ProductCode).Select(l => new OrderLineView(
                l.ProductId, l.ProductCode, l.ProductName, l.Category, l.Unit, l.Quantity, l.ListPrice, l.Gross, l.TradeDiscount, l.Net, l.TaxRate, l.Tax,
                l.LineTotal, l.ReturnedQuantity)).ToList(),
            receipts, returns, shipments, o.ExpectedNetProfit);
    }
}
