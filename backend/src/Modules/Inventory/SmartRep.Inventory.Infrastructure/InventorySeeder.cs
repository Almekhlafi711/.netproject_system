using Microsoft.EntityFrameworkCore;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.Inventory.Infrastructure.Persistence;

namespace SmartRep.Inventory.Infrastructure;

/// <summary>مندوب وأصناف للزرع التجريبي.</summary>
public sealed record DemoVanRep(Guid Id, string Name, Guid? TeamId, string Plate);

/// <summary>
/// مخزون تجريبي (بيئة التطوير فقط): مستودع رئيسي وسيارة لكل مندوب، وأرصدة افتتاحية بحركات «افتتاحي»
/// (BR-09: حتى الرصيد الأول ناتج حركة موثقة، لا رقماً مكتوباً في جدول الأرصدة).
/// </summary>
public sealed class InventorySeeder(InventoryDbContext db, TimeProvider time)
{
    /// <returns>معرّف المستودع الرئيسي (يُربط به أمين المستودع التجريبي).</returns>
    public async Task<Guid> SeedDemoAsync(
        Guid companyId, Guid branchId, IReadOnlyList<DemoVanRep> reps, IReadOnlyList<ProductRef> products, CancellationToken cancellationToken)
    {
        var existing = await db.Locations.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.CompanyId == companyId && l.Code == "WH-MAIN", cancellationToken);
        if (existing is not null)
        {
            return existing.Id;
        }

        var now = time.GetUtcNow().UtcDateTime.AddDays(-14);
        var by = new Actor(Guid.Empty, "الأرصدة الافتتاحية");
        var warehouse = StockLocation.Warehouse(companyId, branchId, "WH-MAIN", "المستودع الرئيسي — صنعاء");
        db.Locations.Add(warehouse);

        var openingDoc = new DocumentRef("Opening", warehouse.Id, "OPEN-HQ-2026");
        for (var i = 0; i < products.Count; i++)
        {
            // كميات متفاوتة، وبعض الأصناف قليلة عمداً لتظهر في «الأصناف الحرجة»
            var qty = i % 7 == 5 ? 12 : 120 + (i * 37 % 260);
            Post(warehouse, products[i], qty, openingDoc, now, by);
        }

        foreach (var (rep, index) in reps.Select((r, i) => (r, i)))
        {
            var van = StockLocation.Van(companyId, branchId, $"VAN-{index + 1:D2}", $"سيارة {rep.Name}", rep.Id, rep.Name, rep.TeamId, rep.Plate);
            db.Locations.Add(van);
            var doc = new DocumentRef("Opening", van.Id, $"OPEN-VAN-{index + 1:D2}");
            foreach (var (product, k) in products.Select((p, k) => (p, k)).Where(x => (x.k + index) % 3 != 0))
            {
                Post(van, product, 4 + ((k * 5 + index * 3) % 18), doc, now, by);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return warehouse.Id;
    }

    private void Post(StockLocation location, ProductRef product, decimal qty, DocumentRef doc, DateTime at, Actor by)
    {
        var balance = StockBalance.Empty(location, product.Id);
        db.Balances.Add(balance);
        db.Movements.Add(StockLedger.Post(location, balance, product, qty, MovementType.Opening, doc, at, by.Id, by.Name).Value);
    }
}
