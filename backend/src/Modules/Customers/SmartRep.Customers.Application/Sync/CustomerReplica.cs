using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;

namespace SmartRep.Customers.Application.Sync;

/// <summary>
/// تطبيق العملاء الواردين من مجال العملاء في الـ ERP (ADR-0009، F3.6): العميل المربوط يُحدَّث بمعرّفه الخارجي، والمحلي غير
/// المربوط يُربط برمزه فيبقى معرّفه وإسناده وفواتيره وزياراته، والجديد يُنشأ. يُربط بفرعه وقائمة أسعاره برمزيهما (مساراهما
/// يسبقان هذا المسار)؛ ورمز فرع لا يقابل فرعاً نشطاً عندنا، أو قائمة لم تصل بعد، خطأ في السجل يُعاد في الدفعة التالية. ولا
/// تمس المزامنة الحقول المحلية (الموقع، الشريحة، المنطقة، الملاحظات، إيقاف الآجل) ولا الإسناد. والجديد من التحميل الأول للمسار
/// كان عميلاً قبل أن تصل إليه المنصة، فلا يُعرف بدء تعامله؛ وما بعده فتحته الشركة الآن (F3.14).
/// </summary>
public sealed class CustomerReplica(ICustomersDbContext db, IOrganizationDirectory organization, ICatalogDirectory catalog)
    : IReplicaApplier<CustomerRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<CustomerRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => Normalize(r.Code)).Distinct(StringComparer.Ordinal).ToList();

        // المزامنة بلا مستخدم: البحث بالشركة صراحةً دون مرشح النطاق
        var known = await db.Customers.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CompanyId == context.CompanyId
                        && ((c.SourceSystem == context.SourceSystem && externalIds.Contains(c.ExternalId!)) || codes.Contains(c.Code)))
            .ToListAsync(cancellationToken);
        var branches = (await organization.GetCompanyBranchesAsync(context.CompanyId, cancellationToken))
            .ToDictionary(b => Normalize(b.Code), b => b.Id, StringComparer.Ordinal);
        var priceLists = (await catalog.GetCompanyPriceListsAsync(context.CompanyId, cancellationToken))
            .ToDictionary(l => Normalize(l.Code), l => l.Id, StringComparer.Ordinal);

        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            if (!branches.TryGetValue(Normalize(record.BranchCode), out var branchId))
            {
                tally.RecordError(record.ExternalId, CustomersErrors.UnknownBranch(record.Code, record.BranchCode).Message);
                continue;
            }

            Guid? priceListId = null;
            if (!string.IsNullOrWhiteSpace(record.PriceListCode))
            {
                if (!priceLists.TryGetValue(Normalize(record.PriceListCode), out var listId))
                {
                    tally.RecordError(record.ExternalId, CustomersErrors.UnknownPriceList(record.Code, record.PriceListCode).Message);
                    continue;
                }

                priceListId = listId;
            }

            var data = new CustomerSourceData(
                record.Code, record.Name, record.LegalName, record.Phone, record.City, record.Address, record.TaxNumber,
                record.CommercialRegister, record.CreditLimit, record.PaymentTermDays, priceListId, branchId, record.IsActive);

            var outcome = tally.ApplyOne(
                known, record, Normalize(record.Code), c => c.Code, context,
                () => Customer.FromSource(
                    context.CompanyId, record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc, context.IsBulkLoad(record.ModifiedAtUtc)),
                c => c.ApplyFromSource(record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc));

            if (outcome is { Created: true } created)
            {
                db.Customers.Add(created.Entity);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }

    private static string Normalize(string code) => code.Trim().ToUpperInvariant();
}
