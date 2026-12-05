using System.Data.Common;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Operations;

// عمليات قناة الموزعين والوكلاء (FR-15، UC-32): يسجلها مدير المبيعات (الشركاء لا يدخلون النظام في هذا الإصدار،
// القسم 1.4.2). كل مستند برقم رسمي متسلسل (FR-09)، والطلبية تُصرف من المستودع في معاملة الترحيل نفسها.

/// <summary>الترحيل: رقم رسمي + صرف من المستودع داخل المعاملة نفسها، ثم رفع حدث الربحية.</summary>
internal static class OrderPosting
{
    public static async Task<Result> PostAsync(
        PartnerOrder order, DbTransaction transaction, IDistributionUnitOfWork uow, IWarehouseStock stock, Actor by, DistributionClock clock,
        string? decidedBy, string? note, CancellationToken cancellationToken)
    {
        var number = await uow.NextNumberAsync("PO", order.BranchId, cancellationToken);
        var issued = await stock.PostAsync(
            new WarehouseStockPosting(order.WarehouseId, true, "PartnerOrder", order.Id, number,
                order.Lines.Select(l => new WarehouseStockLine(l.ProductId, l.ProductCode, l.ProductName, l.Quantity, l.UnitCost)).ToList(), by.Id, by.Name),
            transaction, cancellationToken);
        if (issued.IsFailure)
        {
            return issued;
        }

        order.Post(number, clock.UtcNow, decidedBy, note);
        return Result.Success();
    }
}
