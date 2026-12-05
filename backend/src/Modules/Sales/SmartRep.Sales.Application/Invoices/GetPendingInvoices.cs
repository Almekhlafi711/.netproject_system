using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// طابور الاعتمادات: الفواتير بانتظار قرار من يملكه

public sealed record PendingInvoice(
    Guid Id, Guid CustomerId, string CustomerCode, string CustomerName, Guid RepId, string RepName, PaymentType PaymentType, ApprovalReasons Reasons,
    decimal Total, [property: CostData] decimal Margin, decimal CreditLimit, decimal OpenBalance, decimal RepMaxDiscount, decimal MaxManualDiscount, int LinesCount,
    DateTime CreatedAtUtc, bool CanDecide);

public sealed record GetPendingInvoicesQuery : IQuery<IReadOnlyList<PendingInvoice>>;

internal sealed class GetPendingInvoicesHandler(ISalesDbContext db, SalesAccess access) : IQueryHandler<GetPendingInvoicesQuery, IReadOnlyList<PendingInvoice>>
{
    public async Task<Result<IReadOnlyList<PendingInvoice>>> Handle(GetPendingInvoicesQuery query, CancellationToken cancellationToken)
    {
        var me = access.UserId;
        var canDecide = access.CanDecide;
        return await db.Invoices.AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.PendingApproval)
            .OrderBy(i => i.CreatedAtUtc)
            .Select(i => new PendingInvoice(
                i.Id, i.CustomerId, i.CustomerCode, i.CustomerName, i.RepId, i.RepName, i.PaymentType, i.ApprovalReasons, i.Total, i.NetAmount - i.CostAmount,
                i.CreditLimitAtSale, i.OpenBalanceAtSale, i.RepMaxDiscountAtSale, i.Lines.Max(l => l.ManualDiscountPercent), i.Lines.Count, i.CreatedAtUtc,
                canDecide && i.RepId != me))
            .ToListAsync(cancellationToken);
    }
}
