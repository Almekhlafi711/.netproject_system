using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;

namespace SmartRep.Organization.Application.Sync;

/// <summary>
/// تطبيق الفروع الواردة من مجال المحاسبة في الـ ERP (ADR-0007، القرارات D1 وD3 وD4):
///  - الفرع المربوط يُحدَّث بمعرّفه الخارجي، والنسخة الأقدم من المحفوظة لا تُطبَّق.
///  - الفرع المحلي غير المربوط يُربط بمقابله في الـ ERP **برمزه**، فيبقى معرّفه وكل عملياته (لا فقد بيانات).
///  - الجديد يُنشأ. والرمز المستخدم لفرع مربوط بسجل آخر يُرفض (رمز الفرع فريد ويدخل في الترقيم الرسمي).
///  - الإيقاف هناك يُقبل دائماً ويرفع حدث التنبيه.
/// استعلام واحد يحمّل كل فروع الدفعة (بمعرّفاتها ورموزها) ثم حفظ واحد.
/// </summary>
public sealed class BranchReplica(IOrganizationDbContext db) : IReplicaApplier<BranchRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<BranchRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => CodeFormat.Normalize(r.Code)).Distinct(StringComparer.Ordinal).ToList();

        // المزامنة بلا مستخدم: البحث بالشركة صراحةً دون مرشح النطاق
        var known = await db.Branches.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(b => b.CompanyId == context.CompanyId
                        && ((b.SourceSystem == context.SourceSystem && externalIds.Contains(b.ExternalId!)) || codes.Contains(b.Code)))
            .ToListAsync(cancellationToken);

        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            var code = CodeFormat.Normalize(record.Code);
            var data = new BranchSourceData(record.Code, record.Name, record.City, record.Address, record.Phone, record.CostCenterCode, record.IsActive);

            var branch = known.FirstOrDefault(b => b.ExternalId == record.ExternalId && b.SourceSystem == context.SourceSystem)
                         ?? known.FirstOrDefault(b => b.ExternalId is null && b.Code == code);

            if (known.Any(b => b.Code == code && !ReferenceEquals(b, branch)))
            {
                tally.RecordError(record.ExternalId, OrganizationErrors.BranchCodeTaken(code).Message);
                continue;
            }

            if (branch is null)
            {
                var created = Branch.FromSource(context.CompanyId, record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc);
                if (created.IsFailure)
                {
                    tally.RecordError(record.ExternalId, created.Error.Message);
                    continue;
                }

                db.Branches.Add(created.Value);
                known.Add(created.Value);
                tally.RecordCreated();
                continue;
            }

            var applied = branch.ApplyFromSource(record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc);
            if (applied.IsFailure)
            {
                tally.RecordError(record.ExternalId, applied.Error.Message);
                continue;
            }

            switch (applied.Value)
            {
                case BranchSourceChange.Unchanged:
                    tally.RecordUnchanged();
                    break;
                case BranchSourceChange.Deactivated:
                    tally.RecordDeactivated();
                    break;
                default:
                    tally.RecordUpdated();
                    break;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }
}
