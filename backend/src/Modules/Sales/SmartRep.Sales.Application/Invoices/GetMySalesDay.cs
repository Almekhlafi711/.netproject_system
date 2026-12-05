using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Invoices;

// يوم المندوب في المبيعات

/// <summary>مستند حديث في يوم المندوب؛ للفاتورة رصيدها المتبقي (مسددة أو جزئياً أو غير مسددة).</summary>
public sealed record DocRef(string Kind, Guid Id, string? Number, string CustomerName, decimal Amount, string Status, DateTime AtUtc, decimal Balance = 0, string? PaymentType = null);

/// <summary>
/// يوم المندوب: مبيعاته وتحصيله ونقده اليوم، ووتيرته نحو هدف الشهر. الهدف اليومي العادل = ما تبقى من هدف الشهر
/// (بالصافي قبل الضريبة) ÷ أيام العمل المتبقية شاملة اليوم (الجمعة عطلة)، فيرتفع لمن تأخر وينخفض لمن سبق.
/// هدف التحصيل اليوم = ما استحق على عملائه حتى اليوم ولم يُسدَّد (المتأخر + المستحق اليوم).
/// </summary>
public sealed record MySalesDay(
    bool HasOpenTrip, Guid? VisitCustomerId, string? VisitCustomerName, DateTime? VisitStartedAtUtc, int Invoices, decimal Sales, decimal CashSales,
    decimal CreditSales, decimal Collected, decimal CashInHand, int Pending, [property: CostData] decimal Margin, IReadOnlyList<DocRef> Recent,
    decimal NetSales = 0, decimal DailyTarget = 0, decimal MonthSales = 0, decimal MonthTarget = 0, int WorkDaysLeft = 0,
    decimal DueToCollect = 0, int OverdueCustomers = 0, int Customers = 0);

public sealed record GetMySalesDayQuery : IQuery<MySalesDay>;

internal sealed class GetMySalesDayHandler(ISalesDbContext db, SalesAccess access, SalesClock clock, IFieldDirectory field, IPlanDirectory plans)
    : IQueryHandler<GetMySalesDayQuery, MySalesDay>
{
    public async Task<Result<MySalesDay>> Handle(GetMySalesDayQuery query, CancellationToken cancellationToken)
    {
        var me = access.UserId;
        var today = clock.Today;
        var invoices = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && (i.InvoiceDate == today || i.Status == InvoiceStatus.PendingApproval) && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new { i.Id, i.Number, i.CustomerName, i.Total, i.NetAmount, i.Balance, i.Status, i.PaymentType, i.InvoiceDate, i.CreatedAtUtc, i.PostedAtUtc, Margin = i.NetAmount - i.CostAmount })
            .ToListAsync(cancellationToken);
        var receipts = await db.Receipts.AsNoTracking()
            .Where(r => r.RepId == me && r.ReceiptDate == today)
            .Select(r => new { r.Id, r.Number, r.CustomerName, r.Amount, r.Method, r.IsAutomatic, r.ReceivedAtUtc })
            .ToListAsync(cancellationToken);

        var posted = invoices.Where(i => i.Status == InvoiceStatus.Posted && i.InvoiceDate == today).ToList();
        var visit = await field.GetOpenVisitAsync(me, cancellationToken);
        var recent = invoices.Select(i => new DocRef("Invoice", i.Id, i.Number, i.CustomerName, i.Total, i.Status.ToString(), i.PostedAtUtc ?? i.CreatedAtUtc, i.Balance, i.PaymentType.ToString()))
            .Concat(receipts.Where(r => !r.IsAutomatic).Select(r => new DocRef("Receipt", r.Id, r.Number, r.CustomerName, r.Amount, "Posted", r.ReceivedAtUtc)))
            .OrderByDescending(d => d.AtUtc)
            .Take(12)
            .ToList();

        // وتيرة الشهر: صافي ما رُحّل قبل اليوم (بلا ضريبة، كأساس الهدف) وما تبقى من أيام العمل
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthBefore = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= monthStart && i.InvoiceDate < today)
            .SumAsync(i => (decimal?)i.NetAmount, cancellationToken) ?? 0;
        var target = (await plans.GetTargetsAsync(monthStart, cancellationToken)).FirstOrDefault(t => t.RepId == me);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var workDaysLeft = Enumerable.Range(0, monthEnd.DayNumber - today.DayNumber + 1).Count(d => today.AddDays(d).DayOfWeek != DayOfWeek.Friday);
        var todayNet = posted.Sum(i => i.NetAmount);
        var dailyTarget = target is null ? 0 : Math.Round(Math.Max(0, target.AmountTarget - monthBefore) / Math.Max(1, workDaysLeft), 0);

        // المستحق للتحصيل حتى اليوم على عملائه، وعدد من تأخر منهم
        var due = await db.Invoices.AsNoTracking()
            .Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.Balance > 0 && i.DueDate <= today)
            .GroupBy(i => i.CustomerId)
            .Select(g => new { Amount = g.Sum(x => x.Balance), Late = g.Any(x => x.DueDate < today) })
            .ToListAsync(cancellationToken);
        var customers = await db.Invoices.AsNoTracking().Where(i => i.RepId == me && i.Status == InvoiceStatus.Posted && i.InvoiceDate >= today.AddDays(-60))
            .Select(i => i.CustomerId).Distinct().CountAsync(cancellationToken);

        return new MySalesDay(
            await field.HasOpenTripAsync(me, cancellationToken), visit?.CustomerId, visit?.CustomerName, visit?.CheckInAtUtc,
            posted.Count, posted.Sum(i => i.Total), posted.Where(i => i.PaymentType == PaymentType.Cash).Sum(i => i.Total),
            posted.Where(i => i.PaymentType == PaymentType.Credit).Sum(i => i.Total), receipts.Sum(r => r.Amount),
            receipts.Where(r => r.Method == PaymentMethod.Cash).Sum(r => r.Amount), invoices.Count(i => i.Status == InvoiceStatus.PendingApproval),
            posted.Sum(i => i.Margin), recent,
            todayNet, dailyTarget, monthBefore + todayNet, target?.AmountTarget ?? 0, workDaysLeft,
            due.Sum(d => d.Amount) + receipts.Sum(r => r.Amount), due.Count(d => d.Late), customers);
    }
}
