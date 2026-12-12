using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Credit;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Shared;

/// <summary>
/// رصيد العميل الذي يُقاس عليه الحد الائتماني (F7.5، D7.3):
/// <list type="number">
/// <item><b>لحظي:</b> رصيده في الـ ERP الآن (بمهلة 3 ثوانٍ)، ويُحفظ نسخةً للتعطل.</item>
/// <item><b>محفوظ:</b> إن تعذّر اللحظي فآخر رصيد سُحب ما دام تأكد خلال 24 ساعة (سحبه أو آخر مزامنة ناجحة لمسار الأرصدة)،
/// وتحمل الفاتورة علامته.</item>
/// <item><b>متعذّر:</b> وإلا يُمنع الآجل ويبقى النقدي.</item>
/// <item><b>محلي:</b> العميل غير المربوط بالـ ERP بعد، أو بيئة بلا نظام محاسبة: الذمة المحلية وحدها.</item>
/// </list>
/// وإلى رصيد الـ ERP يُضاف <b>غير المنعكس فيه</b> فقط: المتبقي على فواتير المنصة المرحّلة التي لم يرحّلها الـ ERP حتى وقت
/// الرصيد (<see cref="Domain.Invoices.Invoice.ErpPostedAtUtc"/>)، فلا تُعدّ فاتورة مرتين. والفواتير المنقولة من النظام السابق
/// منعكسة فيه بطبيعتها. أما السندات والمرتجعات المحلية فلا تُطرح منه حتى تصله (سبرنت 8): الخطأ في جهة التشدد لا التساهل.
/// </summary>
public sealed partial class CreditPositions(ISalesDbContext db, IErpCustomerBalances erp, SalesClock clock, ILogger<CreditPositions> logger)
{
    public static readonly TimeSpan MaxCachedAge = TimeSpan.FromHours(24);

    /// <summary>يحسم مصدر الرصيد قبل المعاملة. يفشل بـ D7.3 إن تعذّر اللحظي والمحفوظ.</summary>
    public async Task<Result<CreditBase>> GetBaseAsync(DirectorySalesProfile customer, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(customer.ExternalId) || !erp.IsConfigured)
        {
            return CreditBase.Local;
        }

        var now = clock.UtcNow;
        if (await erp.GetLiveAsync(customer.ExternalId, cancellationToken) is { } live)
        {
            await RememberAsync(customer.CompanyId, customer.Id, live.Balance, live.AsOfUtc, now, cancellationToken);
            return new CreditBase(CreditSource.Live, live.Balance, live.AsOfUtc, now);
        }

        var cached = await db.CustomerErpBalances.AsNoTracking().FirstOrDefaultAsync(b => b.CustomerId == customer.Id, cancellationToken);
        var synced = await erp.LastSyncedAtUtcAsync(customer.CompanyId, cancellationToken);
        if (cached is not null)
        {
            var confirmed = synced is { } s && s > cached.PulledAtUtc ? s : cached.PulledAtUtc;
            if (now - confirmed <= MaxCachedAge)
            {
                return new CreditBase(CreditSource.Cached, cached.Balance, cached.AsOfUtc, confirmed);
            }
        }
        else if (synced is { } s && now - s <= MaxCachedAge)
        {
            // سحب ناجح حديث لكل أرصدة الشركة لم يحمل للعميل رصيداً: لا ذمة عليه في الـ ERP حتى وقته
            return new CreditBase(CreditSource.Cached, 0, s, s);
        }

        return SalesErrors.CreditBalanceUnavailable(cached?.PulledAtUtc ?? synced);
    }

    /// <summary>
    /// الرصيد على الأساس: رصيد الـ ERP + المتبقي على فواتير المنصة غير المنعكسة فيه؛ أو الذمة المحلية. يُستدعى داخل المعاملة
    /// تحت قفل ائتمان العميل.
    /// </summary>
    public async Task<decimal> BalanceAsync(Guid customerId, CreditBase basis, CancellationToken cancellationToken)
    {
        if (basis.Source == CreditSource.Local || basis is not { ErpBalance: { } erpBalance, AsOfUtc: { } asOf })
        {
            return await Receivables.BalanceAsync(db, customerId, cancellationToken);
        }

        var unreflected = await Receivables.OpenInvoices(db, customerId)
            .Where(i => !i.IsMigrated && (i.ErpPostedAtUtc == null || i.ErpPostedAtUtc > asOf))
            .SumAsync(i => (decimal?)i.Balance, cancellationToken) ?? 0;
        return erpBalance + unreflected;
    }

    /// <summary>يحفظ الرصيد اللحظي نسخةً للتعطل. أفضل جهد: تعذّر حفظه لا يُفشل البيع.</summary>
    private async Task RememberAsync(Guid companyId, Guid customerId, decimal balance, DateTime asOfUtc, DateTime pulledAtUtc, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var row = await db.CustomerErpBalances.FirstOrDefaultAsync(b => b.CustomerId == customerId, cancellationToken);
            if (row is null)
            {
                row = CustomerErpBalance.Create(companyId, customerId, balance, asOfUtc, pulledAtUtc);
                db.CustomerErpBalances.Add(row);
            }
            else
            {
                row.Record(balance, asOfUtc, pulledAtUtc);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException ex)
            {
                // قراءتان متزامنتان أنشأتا السطر معاً: يُترك ما لم يُحفظ ويُعاد على السطر القائم
                db.Detach(row);
                LogRememberConflict(logger, customerId, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ERP balance cache write for customer {CustomerId} conflicted")]
    private static partial void LogRememberConflict(ILogger logger, Guid customerId, Exception exception);
}
