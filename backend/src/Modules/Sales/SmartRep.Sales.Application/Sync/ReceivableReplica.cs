using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain.Credit;

namespace SmartRep.Sales.Application.Sync;

/// <summary>
/// أرصدة ذمم العملاء الواردة من مجال المحاسبة (F7.5، D7.3): كل سجل يحدّث «آخر رصيد سُحب» لعميله، بالرصيد ووقته في الـ ERP
/// ووقت سحبه الآن. هي احتياط الاستعلام اللحظي حين يتعذّر. والسجل لعميل لم يصل بعد (مسار العملاء يسبقه) خطأ يُعاد في الدفعة
/// التالية. آمن للتكرار، ولا يعيد رصيداً إلى وقت أقدم من المحفوظ.
/// </summary>
public sealed class ReceivableReplica(ISalesDbContext db, ICustomerDirectory customers) : IReplicaApplier<ReceivableRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<ReceivableRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var ids = await customers.GetIdsByExternalIdAsync(
            context.CompanyId, records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList(), cancellationToken);

        // تشغيلان متزامنان للمسار (موعده والتشغيل اليدوي أو مزامنة البدء) قد ينشئان سطر العميل نفسه أو يعدّلانه معاً:
        // يُترك ما لم يُحفظ ويُعاد التطبيق على ما صار في القاعدة. التطبيق نفسه آمن للتكرار
        for (var attempt = 1; ; attempt++)
        {
            var (tally, touched) = await StageAsync(records, ids, context, cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return tally.ToResult();
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                foreach (var row in touched)
                {
                    db.Detach(row);
                }
            }
        }
    }

    private async Task<(ReplicaTally Tally, List<CustomerErpBalance> Touched)> StageAsync(
        IReadOnlyList<ReceivableRecord> records, IReadOnlyDictionary<string, Guid> ids, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var customerIds = ids.Values.ToList();
        var known = await db.CustomerErpBalances.Where(b => customerIds.Contains(b.CustomerId)).ToDictionaryAsync(b => b.CustomerId, cancellationToken);

        foreach (var record in records.OrderBy(r => r.AsOfUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            if (!ids.TryGetValue(record.ExternalId, out var customerId))
            {
                tally.RecordError(record.ExternalId, $"رصيد لعميل غير معروف بعد في المنصة (المعرّف {record.ExternalId}): يُعاد بعد مزامنة العملاء.");
                continue;
            }

            var asOf = DateTime.SpecifyKind(record.AsOfUtc == default ? record.ModifiedAtUtc : record.AsOfUtc, DateTimeKind.Utc);
            if (known.TryGetValue(customerId, out var row))
            {
                var before = (row.Balance, row.AsOfUtc);
                row.Record(record.Balance, asOf, context.NowUtc);
                if ((row.Balance, row.AsOfUtc) == before)
                {
                    tally.RecordUnchanged();
                }
                else
                {
                    tally.RecordUpdated();
                }
            }
            else
            {
                row = CustomerErpBalance.Create(context.CompanyId, customerId, record.Balance, asOf, context.NowUtc);
                db.CustomerErpBalances.Add(row);
                known[customerId] = row;
                tally.RecordCreated();
            }
        }

        return (tally, known.Values.ToList());
    }
}
