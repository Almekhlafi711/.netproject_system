using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Organization.Application.Abstractions;

namespace SmartRep.Organization.Application.Sync;

/// <summary>
/// تطبيق ملف الشركة الوارد من مجال المحاسبة في الـ ERP (ADR-0007، القرار D2) على شركة التثبيت. لا يُنشئ شركات: التثبيت
/// لشركة واحدة سجلها موجود برمزها، والسجل الوارد يُربط به أول مرة بشرط تطابق الرمز ثم يحدّثه.
/// </summary>
public sealed class CompanyReplica(IOrganizationDbContext db) : IReplicaApplier<CompanyRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<CompanyRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();

        // المزامنة بلا مستخدم: البحث بالمعرّف صراحةً دون مرشح النطاق
        var company = await db.Companies.IgnoreQueryFilters([QueryFilters.DataScope])
            .FirstOrDefaultAsync(c => c.Id == context.CompanyId, cancellationToken);
        if (company is null)
        {
            foreach (var record in records)
            {
                tally.RecordError(record.ExternalId, "شركة التثبيت غير موجودة.");
            }

            return tally.ToResult();
        }

        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc))
        {
            var applied = company.ApplyFromSource(
                record.ExternalId, context.SourceSystem, record.Code, record.Name, record.TaxNumber, record.IsActive, record.ModifiedAtUtc, context.NowUtc);
            if (applied.IsFailure)
            {
                tally.RecordError(record.ExternalId, applied.Error.Message);
            }
            else if (applied.Value)
            {
                tally.RecordUpdated();
            }
            else
            {
                tally.RecordUnchanged();
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }
}
