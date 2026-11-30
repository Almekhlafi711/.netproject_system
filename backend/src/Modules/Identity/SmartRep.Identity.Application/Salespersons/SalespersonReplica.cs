using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Salespersons;

namespace SmartRep.Identity.Application.Salespersons;

/// <summary>
/// تطبيق مندوبي المبيعات الواردين من مجال المبيعات في الـ ERP (ADR-0007، الوحدة 2). يربط فرع كل مندوب برمزه بالفرع
/// المُزامَن، ويرفض الرمز المكرر، ثم يطبّق أثر الإيقاف والنقل على الحساب المربوط (<see cref="RepAccountSync"/>) ويجدد جلسته.
/// </summary>
public sealed class SalespersonReplica(
    IIdentityDbContext db,
    IOrganizationDirectory organization,
    RepAccountSync accounts,
    ISecurityStampCache stampCache,
    ISessionSignal sessions) : IReplicaApplier<SalespersonRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<SalespersonRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => r.Code.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var known = await db.Salespersons
            .Where(s => s.CompanyId == context.CompanyId
                        && ((s.SourceSystem == context.SourceSystem && externalIds.Contains(s.ExternalId!)) || codes.Contains(s.Code)))
            .ToListAsync(cancellationToken);

        var branches = new Dictionary<string, DirectoryBranch?>(StringComparer.OrdinalIgnoreCase);
        var affected = new List<Guid>();

        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            if (!branches.TryGetValue(record.BranchCode, out var branch))
            {
                branch = await organization.FindBranchByCodeAsync(context.CompanyId, record.BranchCode, cancellationToken);
                branches[record.BranchCode] = branch;
            }

            if (branch is null)
            {
                tally.RecordError(record.ExternalId, IdentityErrors.UnknownSalespersonBranch(record.BranchCode).Message);
                continue;
            }

            var salesperson = known.FirstOrDefault(s => s.ExternalId == record.ExternalId && s.SourceSystem == context.SourceSystem);
            if (known.Any(s => s.Code == record.Code.Trim() && !ReferenceEquals(s, salesperson)))
            {
                tally.RecordError(record.ExternalId, IdentityErrors.SalespersonLinkedElsewhere(record.Code).Message);
                continue;
            }

            if (salesperson is null)
            {
                var created = Salesperson.FromSource(
                    context.CompanyId, record.ExternalId, context.SourceSystem, record.Code, record.Name, record.Phone, branch.Id, record.IsActive,
                    record.ModifiedAtUtc, context.NowUtc);
                if (created.IsFailure)
                {
                    tally.RecordError(record.ExternalId, created.Error.Message);
                    continue;
                }

                db.Salespersons.Add(created.Value);
                known.Add(created.Value);
                tally.RecordCreated();
                continue;
            }

            var applied = salesperson.ApplyFromSource(
                record.ExternalId, context.SourceSystem, record.Code, record.Name, record.Phone, branch.Id, record.IsActive, record.ModifiedAtUtc, context.NowUtc);
            if (applied.IsFailure)
            {
                tally.RecordError(record.ExternalId, applied.Error.Message);
                continue;
            }

            if (!applied.Value.Applied)
            {
                tally.RecordUnchanged();
                continue;
            }

            if (await accounts.ApplyAsync(salesperson, applied.Value, cancellationToken) is { } userId)
            {
                affected.Add(userId);
            }

            if (applied.Value.Deactivated)
            {
                tally.RecordDeactivated();
            }
            else
            {
                tally.RecordUpdated();
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var userId in affected)
        {
            await stampCache.InvalidateAsync(userId, cancellationToken);
        }

        if (affected.Count > 0)
        {
            await sessions.SessionChangedAsync(affected, "access", cancellationToken);
        }

        return tally.ToResult();
    }
}
