using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.Sync;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Application.CompanySystems;

/// <summary>
/// رصيد العميل في الـ ERP (F7.5، D7.3): الاستعلام اللحظي من مجال المحاسبة بمهلة <see cref="LiveTimeout"/> لا تُطيل البيع
/// (تقطع محاولات المرونة كلها)، وأي فشل ← null فيرجع المستدعي إلى آخر رصيد مسحوب. ووقت آخر سحب ناجح لمسار الأرصدة.
/// </summary>
public sealed partial class ErpCustomerBalances(ICompanySystemsClient client, IIntegrationDbContext db, ILogger<ErpCustomerBalances> logger)
    : IErpCustomerBalances
{
    public static readonly TimeSpan LiveTimeout = TimeSpan.FromSeconds(3);

    public bool IsConfigured => client.IsConfigured(SourceSystems.Accounting);

    public async Task<CustomerBalanceReading?> GetLiveAsync(string customerExternalId, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(LiveTimeout);
        try
        {
            var reading = await client.GetAsync<CustomerBalanceReading>(
                SourceSystems.Accounting, $"customer-balances/{Uri.EscapeDataString(customerExternalId)}", timeout.Token);
            if (!string.Equals(reading.CustomerExternalId, customerExternalId, StringComparison.Ordinal) || reading.AsOfUtc == default)
            {
                LogInvalid(logger, customerExternalId);
                return null;
            }

            return reading with { AsOfUtc = DateTime.SpecifyKind(reading.AsOfUtc, DateTimeKind.Utc) };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(logger, customerExternalId, $"لم يستجب خلال {LiveTimeout.TotalSeconds:0} ثوانٍ");
            return null;
        }
        catch (CompanySystemException ex)
        {
            LogUnavailable(logger, customerExternalId, ex.Message);
            return null;
        }
    }

    public Task<DateTime?> LastSyncedAtUtcAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.SyncStates.AsNoTracking()
            .Where(s => s.CompanyId == companyId && s.Feed == SyncFeedCatalog.Names.Receivables)
            .Select(s => s.LastSuccessAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ERP live balance unavailable for customer {CustomerExternalId}: {Reason}")]
    private static partial void LogUnavailable(ILogger logger, string customerExternalId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ERP live balance for customer {CustomerExternalId} was invalid (wrong customer or no as-of time)")]
    private static partial void LogInvalid(ILogger logger, string customerExternalId);
}
