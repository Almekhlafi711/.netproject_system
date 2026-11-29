using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Pricing;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Shared;

/// <summary>سطر بيع كما يدخله المندوب: الصنف والكمية والخصم اليدوي (%).</summary>
public sealed record SaleLineInput(Guid ProductId, decimal Quantity, decimal DiscountPercent = 0);

/// <summary>ساعة الشركة (اليمن UTC+3): «اليوم» وتواريخ الاستحقاق والأعمار تُحسب بها لا بتوقيت الخادم.</summary>
public sealed class SalesClock(TimeProvider time)
{
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.AddHours(3));

    /// <summary>بداية يوم محلي بتوقيت UTC (لمقارنة أعمدة *Utc).</summary>
    public static DateTime StartUtc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue).AddHours(-3);
}

/// <summary>المستخدم الحالي في عمليات المبيعات.</summary>
public sealed class SalesAccess(ICurrentUser currentUser)
{
    public Actor Me => new(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—");

    public SellerSnapshot Seller => new(currentUser.UserId, Me.Name, currentUser.Scope.TeamId);

    public bool IsRep => currentUser.Scope.Level == ScopeLevel.Own;

    public bool CanDecide => currentUser.HasPermission(Permissions.Governance.ApprovalsDecide);

    public Guid UserId => currentUser.UserId;
}

/// <summary>بيانات العميل التجارية من دليل العملاء (ضمن نطاق المستخدم: المندوب يصل لعملائه فقط).</summary>
public sealed class CustomerProfiles(ICustomerDirectory customers)
{
    public async Task<Result<DirectorySalesProfile>> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var found = await customers.GetSalesProfilesAsync([customerId], cancellationToken);
        if (found.Count == 0)
        {
            return SalesErrors.CustomerNotFound;
        }

        return found[0];
    }

    public static CustomerSnapshot Snapshot(DirectorySalesProfile p) =>
        new(p.Id, p.Code, p.Name, p.CompanyId, p.BranchId, p.PriceListId, p.CreditLimit, p.PaymentTermDays);
}

/// <summary>التسعير بقائمة العميل وقواعد الخصم الكمي السارية (UC-10 الخطوة 3).</summary>
public sealed class InvoicePricer(ICatalogDirectory catalog)
{
    public async Task<Result<(DirectoryPriceList List, IReadOnlyList<PricedLine> Lines)>> PriceAsync(
        Guid? priceListId, IReadOnlyList<SaleLineInput> input, DateOnly date, CancellationToken cancellationToken)
    {
        var lines = input.Where(l => l.Quantity > 0).ToList();
        if (lines.Count == 0)
        {
            return SalesErrors.EmptyLines;
        }

        if (lines.Select(l => l.ProductId).Distinct().Count() != lines.Count)
        {
            return SalesErrors.DuplicateLines;
        }

        var (list, prices) = await catalog.GetPricesAsync(priceListId, lines.Select(l => l.ProductId).ToList(), date, cancellationToken);
        if (list is null)
        {
            return SalesErrors.NoPriceList;
        }

        var rules = (await catalog.GetDiscountRulesAsync(date, cancellationToken)).Select(ToRule).ToList();
        var byId = prices.ToDictionary(p => p.ProductId);
        if (lines.FirstOrDefault(l => !byId.ContainsKey(l.ProductId)) is { } missing)
        {
            var product = await catalog.GetProductsAsync([missing.ProductId], cancellationToken);
            return SalesErrors.NotPriced(product.Count > 0 ? product[0].Name : missing.ProductId.ToString());
        }

        var priced = lines.Select(l => PricingEngine.Price(ToInfo(byId[l.ProductId]), l.Quantity, l.DiscountPercent, rules)).ToList();

        return (list, priced);
    }

    public static PriceInfo ToInfo(DirectoryPrice p) => new(p.ProductId, p.Code, p.Name, p.Category, p.Unit, p.Price, p.MinPrice, p.TaxRate, p.StandardCost);

    public static QuantityRule ToRule(DirectoryDiscountRule r) => new(r.Name, r.Target, r.Category, r.ProductId, r.MinQuantity, r.DiscountPercent);
}

/// <summary>
/// ذمة العميل: مجموع أرصدة فواتيره المرحّلة ناقص إشعاراته الدائنة. تُحسب على كل فواتير العميل
/// بصرف النظر عن المندوب الذي باع (العميل قد يُنقل بين المناديب)، والوصول للعميل نفسه محكوم بدليل العملاء.
/// </summary>
public static class Receivables
{
    public static IQueryable<Invoice> OpenInvoices(ISalesDbContext db, Guid customerId) =>
        db.Invoices.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(i => i.CustomerId == customerId && i.Status == InvoiceStatus.Posted && i.Balance > 0);

    public static async Task<decimal> BalanceAsync(ISalesDbContext db, Guid customerId, CancellationToken cancellationToken)
    {
        var invoices = await OpenInvoices(db, customerId).SumAsync(i => (decimal?)i.Balance, cancellationToken) ?? 0;
        var credits = await db.CreditNotes.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CustomerId == customerId).SumAsync(c => (decimal?)(c.Amount - c.AppliedToInvoice), cancellationToken) ?? 0;
        return invoices - credits;
    }
}
