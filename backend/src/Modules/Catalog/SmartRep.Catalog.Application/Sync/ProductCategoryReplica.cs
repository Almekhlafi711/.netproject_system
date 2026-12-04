using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.Categories;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Catalog.Application.Sync;

/// <summary>
/// تطبيق الفئات الواردة من مجال المخزون (ADR-0009، D4.4). الصنف يحمل اسم فئته للعرض والتجميع، فإن وصلت فئة أو تغيّر اسمها
/// تبعتها أصنافها، وتبعتها قواعد الخصم الكمي المحلية المضبوطة على اسمها القديم (فلا تتوقف بصمت)، في الحفظ نفسه.
/// </summary>
public sealed class ProductCategoryReplica(ICatalogDbContext db) : IReplicaApplier<ProductCategoryRecord>
{
    public async Task<ReplicaApplyResult> ApplyAsync(IReadOnlyList<ProductCategoryRecord> records, ReplicaContext context, CancellationToken cancellationToken)
    {
        var tally = new ReplicaTally();
        var externalIds = records.Select(r => r.ExternalId).Distinct(StringComparer.Ordinal).ToList();
        var codes = records.Select(r => CatalogCode.Normalize(r.Code)).Distinct(StringComparer.Ordinal).ToList();

        // المزامنة بلا مستخدم: البحث بالشركة صراحةً دون مرشح النطاق
        var known = await db.ProductCategories.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(c => c.CompanyId == context.CompanyId
                        && ((c.SourceSystem == context.SourceSystem && externalIds.Contains(c.ExternalId!)) || codes.Contains(c.Code)))
            .ToListAsync(cancellationToken);

        // الرمز ← (الاسم قبل الدفعة إن كان قائماً، والاسم بعدها)
        var names = new Dictionary<string, (string? Before, string After)>(StringComparer.Ordinal);
        foreach (var record in records.OrderBy(r => r.ModifiedAtUtc).ThenBy(r => r.ExternalId, StringComparer.Ordinal))
        {
            var data = new ProductCategorySourceData(record.Code, record.Name, record.IsActive);
            string? before = null;
            var outcome = tally.ApplyOne(
                known, record, CatalogCode.Normalize(record.Code), c => c.Code, context,
                () => ProductCategory.FromSource(context.CompanyId, record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc),
                c =>
                {
                    before = c.Name;
                    return c.ApplyFromSource(record.ExternalId, context.SourceSystem, data, record.ModifiedAtUtc, context.NowUtc);
                });

            if (outcome is not { } applied)
            {
                continue;
            }

            if (applied.Created)
            {
                db.ProductCategories.Add(applied.Entity);
            }

            if (applied.Created || before != applied.Entity.Name)
            {
                names[applied.Entity.Code] = (names.TryGetValue(applied.Entity.Code, out var earlier) ? earlier.Before : before, applied.Entity.Name);
            }
        }

        await FollowNamesAsync(context.CompanyId, names, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return tally.ToResult();
    }

    private async Task FollowNamesAsync(Guid companyId, Dictionary<string, (string? Before, string After)> names, CancellationToken cancellationToken)
    {
        if (names.Count == 0)
        {
            return;
        }

        var codes = names.Keys.ToList();
        var products = await db.Products.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(p => p.CompanyId == companyId && p.CategoryCode != null && codes.Contains(p.CategoryCode))
            .ToListAsync(cancellationToken);
        foreach (var product in products.Where(p => p.Category != names[p.CategoryCode!].After))
        {
            product.FollowCategory(names[product.CategoryCode!].After);
        }

        var renamed = names.Values.Where(n => n.Before is not null && n.Before != n.After).ToList();
        if (renamed.Count == 0)
        {
            return;
        }

        var previous = renamed.Select(n => n.Before!).ToList();
        var rules = await db.DiscountRules.IgnoreQueryFilters([QueryFilters.DataScope])
            .Where(r => r.CompanyId == companyId && r.Category != null && previous.Contains(r.Category))
            .ToListAsync(cancellationToken);
        // كل قاعدة تتبع اسمها الأصلي مرة واحدة، فلا تنتقل مرتين إن تبادلت فئتان اسميهما في الدفعة نفسها
        foreach (var rule in rules)
        {
            var original = rule.Category!;
            rule.FollowCategoryRename(original, renamed.First(n => n.Before == original).After);
        }
    }
}
