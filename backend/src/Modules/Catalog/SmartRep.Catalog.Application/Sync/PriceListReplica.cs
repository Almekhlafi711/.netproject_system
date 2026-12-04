using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Catalog.Application.Sync;

/// <summary>
/// تطبيق قوائم الأسعار الواردة من مجال المبيعات (ADR-0009، D3.1): القائمة سجل واحد بأسعار أصنافها، والأصناف برموزها في
/// نسخة الأصناف (مسارها يسبق هذا المسار). قائمة فيها صنف لم يصل بعد لا تُطبَّق جزئياً: تبقى على نسختها السابقة وتُسجَّل في
/// أخطاء المزامنة فتُعاد. والقائمة التي تصير افتراضية تنزع الافتراضية عن غيرها (الافتراضية واحدة).
/// </summary>
public sealed class PriceListReplica(ICatalogDbContext db) : IReplicaApplier<PriceListRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<PriceListRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => CatalogCode.Normalize(r.Code)).Distinct(StringComparer.Ordinal).ToList();
        var productCodes = records.SelectMany(r => r.Prices).Select(p => CatalogCode.Normalize(p.ProductCode)).Distinct(StringComparer.Ordinal).ToList();

        var known = await db.PriceLists.IgnoreQueryFilters([QueryFilters.DataScope]).Include(l => l.Lines)
            .Where(l => l.CompanyId == context.CompanyId
                        && ((l.SourceSystem == context.SourceSystem && externalIds.Contains(l.ExternalId!)) || codes.Contains(l.Code)))
            .ToListAsync(cancellationToken);
        var products = await db.Products.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(p => p.CompanyId == context.CompanyId && productCodes.Contains(p.Code))
            .ToDictionaryAsync(p => p.Code, p => p.Id, StringComparer.Ordinal, cancellationToken);

        PriceList? newDefault = null;
        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            var code = CatalogCode.Normalize(record.Code);
            var missing = record.Prices.Select(p => CatalogCode.Normalize(p.ProductCode)).Where(c => !products.ContainsKey(c)).Distinct().ToList();
            if (missing.Count > 0)
            {
                tally.RecordError(record.ExternalId, CatalogErrors.UnknownProductsInList(code, missing).Message);
                continue;
            }

            var data = new PriceListSourceData(
                record.Code, record.Name, record.Currency, record.ValidFrom, record.ValidTo, record.IsDefault, record.IsActive,
                record.Prices.Select(p => new SourcePrice(products[CatalogCode.Normalize(p.ProductCode)], CatalogCode.Normalize(p.ProductCode), p.Price)).ToList());

            var outcome = tally.ApplyOne(
                known, record, code, l => l.Code, context,
                () => PriceList.FromSource(context.CompanyId, record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc),
                l => l.ApplyFromSource(record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc));

            if (outcome is not { } applied)
            {
                continue;
            }

            if (applied.Created)
            {
                db.PriceLists.Add(applied.Entity);
            }

            if (applied.Change != SourceChange.Unchanged && applied.Entity.IsDefault)
            {
                newDefault = applied.Entity;
            }
        }

        if (newDefault is not null)
        {
            // المحفوظة افتراضيةً في القاعدة، وما صار افتراضياً قبلها في هذه الدفعة
            var others = await db.PriceLists.IgnoreQueryFilters([QueryFilters.DataScope])
                .Where(l => l.CompanyId == context.CompanyId && l.IsDefault && l.Id != newDefault.Id)
                .ToListAsync(cancellationToken);
            foreach (var list in others.Concat(known).Where(l => l.IsDefault && !ReferenceEquals(l, newDefault)))
            {
                list.YieldDefault();
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }
}
