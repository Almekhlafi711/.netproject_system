using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.Products;

namespace SmartRep.Catalog.Application.Sync;

/// <summary>
/// تطبيق الأصناف الواردة من مجال المخزون (ADR-0009): الصنف المربوط يُحدَّث بمعرّفه الخارجي، والمحلي غير المربوط يُربط
/// برمزه فيبقى معرّفه ومبيعاته وتحليلاته، والجديد يُنشأ. اسم الفئة من نسخة الفئات (مسارها يسبق هذا المسار)، ورمزها نفسه إن
/// لم تصل بعد (تُصحّحه الفئة حين تصل). استعلامان يحمّلان كل ما تحتاجه الدفعة، ثم حفظ واحد.
/// </summary>
public sealed class ProductReplica(ICatalogDbContext db) : IReplicaApplier<ProductRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<ProductRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => CatalogCode.Normalize(r.Code)).Distinct(StringComparer.Ordinal).ToList();
        var categoryCodes = records.Where(r => r.CategoryCode is not null).Select(r => CatalogCode.Normalize(r.CategoryCode!)).Distinct(StringComparer.Ordinal).ToList();

        var known = await db.Products.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(p => p.CompanyId == context.CompanyId
                        && ((p.SourceSystem == context.SourceSystem && externalIds.Contains(p.ExternalId!)) || codes.Contains(p.Code)))
            .ToListAsync(cancellationToken);
        var categories = await db.ProductCategories.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CompanyId == context.CompanyId && categoryCodes.Contains(c.Code))
            .ToDictionaryAsync(c => c.Code, c => c.Name, StringComparer.Ordinal, cancellationToken);

        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            var categoryCode = record.CategoryCode is null ? null : CatalogCode.Normalize(record.CategoryCode);
            var categoryName = categoryCode is null ? Product.Uncategorized : categories.GetValueOrDefault(categoryCode) ?? categoryCode;
            var data = new ProductSourceData(
                record.Code, record.Name, record.Barcode, categoryCode, categoryName, record.Brand, record.Unit, record.PackSize,
                record.UnitCost, record.UnitCostChangedAtUtc, record.TaxRate, record.IsActive);

            var outcome = tally.ApplyOne(
                known, record, CatalogCode.Normalize(record.Code), p => p.Code, context,
                () => Product.FromSource(context.CompanyId, record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc),
                p => p.ApplyFromSource(record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc));

            if (outcome is { Created: true } created)
            {
                db.Products.Add(created.Entity);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }
}
