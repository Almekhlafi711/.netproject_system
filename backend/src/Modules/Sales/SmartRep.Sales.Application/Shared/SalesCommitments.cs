using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Shared;

/// <summary>
/// التزامات الفاتورة المعلّقة قبل ترحيلها (F7.3 + F7.4): لا تخصم المخزون ولا تقيّد الذمة حتى الاعتماد، لكنها:
/// <list type="bullet">
/// <item><b>تحجز كمياتها</b> من سيارة مندوبها (D7.2): المتاح للبيع = الرصيد − المحجوز للمعلّقات الأخرى، فالمحجوز لا يُباع.</item>
/// <item><b>تدخل تعرّض العميل</b> إن كانت آجلة: التعرّض = الذمة المرحّلة − الأرصدة الدائنة + الآجل المعلّق. فلا تُرحَّل
/// فاتورة آجلة ضمن الحد ثم يُعتمد بعدها معلّق يتجاوزه معها دون أن يرى المعتمِد ذلك. أما تنفيذ الاعتماد فيقيس على المرحّل
/// وحده (<c>InvoiceApprovalEffect</c>).</item>
/// </list>
/// الحجز والتعرّض يُقرآن تحت قفلين في معاملة العملية (<see cref="SalesLocks"/>)، فلا يقرأ طلبان متزامنان القيمة نفسها.
/// </summary>
public static class SalesCommitments
{
    /// <summary>الكميات المحجوزة لفواتير المندوب المعلّقة لكل صنف، عدا <paramref name="except"/> (الفاتورة التي تُعتمد الآن).</summary>
    public static Task<Dictionary<Guid, decimal>> ReservedAsync(ISalesDbContext db, Guid repId, Guid? except, CancellationToken cancellationToken) =>
        db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(i => i.RepId == repId && i.Status == InvoiceStatus.PendingApproval && i.Id != except)
            .SelectMany(i => i.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Quantity, cancellationToken);

    /// <summary>الآجل المعلّق للعميل (يدخل تعرّضه ولا يدخل ذمته).</summary>
    public static async Task<decimal> PendingCreditAsync(ISalesDbContext db, Guid customerId, CancellationToken cancellationToken) =>
        await db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(i => i.CustomerId == customerId && i.Status == InvoiceStatus.PendingApproval && i.PaymentType == PaymentType.Credit)
            .SumAsync(i => (decimal?)i.Total, cancellationToken) ?? 0;

    /// <summary>تعرّض العميل الائتماني المحلي: الذمة المرحّلة − الأرصدة الدائنة + الآجل المعلّق.</summary>
    public static async Task<decimal> ExposureAsync(ISalesDbContext db, Guid customerId, CancellationToken cancellationToken) =>
        await Receivables.BalanceAsync(db, customerId, cancellationToken) + await PendingCreditAsync(db, customerId, cancellationToken);

    /// <summary>المتاح للبيع لكل صنف بعد الحجز.</summary>
    public static decimal Available(IReadOnlyDictionary<Guid, decimal> balances, IReadOnlyDictionary<Guid, decimal> reserved, Guid productId) =>
        Math.Max(0, balances.GetValueOrDefault(productId) - reserved.GetValueOrDefault(productId));

    /// <summary>BR-05 بعد الحجز: كل سطر لا يتجاوز المتاح من صنفه، وإلا رفض برسالة المتاح.</summary>
    public static Result CheckStock(
        IEnumerable<(Guid ProductId, string Name, decimal Quantity)> lines, IReadOnlyDictionary<Guid, decimal> balances, IReadOnlyDictionary<Guid, decimal> reserved)
    {
        foreach (var line in lines)
        {
            var available = Available(balances, reserved, line.ProductId);
            if (line.Quantity > available)
            {
                return Result.Failure(SalesErrors.InsufficientVanStock(line.Name, available, line.Quantity));
            }
        }

        return Result.Success();
    }
}
