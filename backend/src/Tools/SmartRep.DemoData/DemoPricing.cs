using Microsoft.EntityFrameworkCore;
using SmartRep.Catalog.Domain.Discounts;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Catalog.Infrastructure.Persistence;

namespace SmartRep.DemoData;

/// <summary>
/// ضوابط البيع المحلية التجريبية (D3.1): الأصناف وقوائم الأسعار تصل من الـ ERP بالمزامنة (ADR-0009، المسارات في
/// <see cref="DemoOrganization"/>)، وهذا يضبط ما يملكه مدير المبيعات عليها كما يضبطه في الواقع: الحد الأدنى 90% من سعر كل
/// صنف (يتسع للخصم الكمي وخصم المندوب 5% ولخصم أعلى باعتماد)، وثلاث قواعد خصم كمي. آمن للتكرار.
/// </summary>
internal static class DemoPricing
{
    /// <returns>معرّفات القوائم حسب الرمز (WHL جملة، RTL تجزئة، SPM سوبرماركت).</returns>
    public static async Task<IReadOnlyDictionary<string, Guid>> SeedAsync(IServiceProvider services, Guid companyId, CancellationToken ct)
    {
        var db = services.GetRequiredService<CatalogDbContext>();
        var lists = await db.PriceLists.IgnoreQueryFilters().Include(l => l.Lines).Where(l => l.CompanyId == companyId).ToListAsync(ct);
        if (lists.Count == 0)
        {
            throw new InvalidOperationException(
                "لم تصل قوائم الأسعار من الـ ERP. شغّل المحاكي src/Tools/SmartRep.CompanySimulator وتأكد من إعداد " +
                "CompanySystems:inventory وCompanySystems:sales، ثم أعد التشغيل.");
        }

        // السعر الجديد من الـ ERP يبدأ حده بالسعر نفسه؛ ما لم يُضبط بعد يأخذ 90%
        foreach (var list in lists)
        {
            var pending = list.Lines.Where(l => l.MinPrice == l.Price)
                .Select(l => new MinPriceInput(l.ProductId, Math.Round(l.Price * 0.90m, 0)))
                .ToList();
            if (pending.Count > 0 && list.SetMinPrices(pending) is { IsFailure: true } failed)
            {
                throw new InvalidOperationException(failed.Error.Message);
            }
        }

        if (!await db.DiscountRules.IgnoreQueryFilters().AnyAsync(r => r.CompanyId == companyId, ct))
        {
            var start = new DateOnly(DateTime.UtcNow.Year, 1, 1);
            var water = await db.Products.IgnoreQueryFilters().Where(p => p.CompanyId == companyId && p.Code == "BEV-001").Select(p => p.Id).FirstAsync(ct);
            db.DiscountRules.Add(DiscountRule.Create(companyId, "خصم كمية الألبان", DiscountTarget.Category, "ألبان", null, 10, 3, start, null).Value);
            db.DiscountRules.Add(DiscountRule.Create(companyId, "عرض المياه الصيفي", DiscountTarget.Product, null, water, 20, 5, start, null).Value);
            db.DiscountRules.Add(DiscountRule.Create(companyId, "خصم الطلبيات الكبيرة", DiscountTarget.AllProducts, null, null, 100, 2, start, null).Value);
        }

        await db.SaveChangesAsync(ct);
        return lists.ToDictionary(l => l.Code, l => l.Id);
    }
}
