using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.Distribution.Infrastructure.Persistence;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.Distribution.Infrastructure;

/// <summary>سعر صنف كما يحتاجه الزرع التجريبي (من قائمة الأسعار الافتراضية).</summary>
public sealed record DemoChannelProduct(Guid Id, string Code, string Name, string Category, string Unit, decimal Price, decimal TaxRate, decimal Cost);

/// <summary>شريك تجريبي بشروطه وسلوكه: حجم طلبياته، وتأخره عن الأجل، وحملاته.</summary>
public sealed record DemoChannelPartner(DirectoryPartner Partner, int OrderEveryDays, int UnitsPerOrder, int LateDays, int Campaigns);

/// <summary>
/// تاريخ قناة الشركاء 95 يوماً (منقول من «النظام السابق» بلا أثر مخزني، كتاريخ المبيعات): طلبيات وشحنات وتحصيلات
/// ومرتجعات وحملات. الموزع الأكبر مسحوبات يأخذ أعلى خصم وحافز ويتأخر في السداد وتكثر حملاته — فيبدو الأفضل بالمبيعات
/// ويظهر خاسراً بصافي الربح (فخ المبيعات الخادعة، القسم 1.2).
/// استكمال: إن انتهى التاريخ المزروع قبل أمس تُضاف طلبيات الأيام الناقصة بالسلوك نفسه، وتُسدَّد الطلبيات القائمة في مواعيدها،
/// وتتجدد الحملات — إضافةً فقط بلا حذف.
/// </summary>
public sealed class DistributionSeeder(DistributionDbContext db)
{
    public async Task SeedDemoAsync(
        Guid companyId, string branchCode, Guid warehouseId, IReadOnlyList<DemoChannelPartner> partners, IReadOnlyList<DemoChannelProduct> products,
        DateOnly today, CancellationToken cancellationToken)
    {
        var last = await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).Where(o => o.CompanyId == companyId).MaxAsync(o => (DateOnly?)o.OrderDate, cancellationToken);
        if (products.Count == 0 || partners.Count == 0 || (last is { } l && l >= today.AddDays(-1)))
        {
            return;
        }

        var catchUp = last is not null;

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var rnd = new Random(catchUp ? last!.Value.DayNumber : 20261013);
            var manager = new Actor(Guid.Empty, "مدير المبيعات (منقول)");
            var start = catchUp ? last!.Value.AddDays(1) : today.AddDays(-95);

            foreach (var demo in partners)
            {
                var snapshot = PartnerProfiles.Snapshot(demo.Partner);
                var orders = new List<PartnerOrder>();
                var lastOrder = catchUp
                    ? await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope]).Where(o => o.PartnerId == demo.Partner.Id).MaxAsync(o => (DateOnly?)o.OrderDate, cancellationToken)
                    : null;
                var first = lastOrder is { } lo ? lo.AddDays(demo.OrderEveryDays + rnd.Next(-1, 2)) : start.AddDays(rnd.Next(0, 4));
                var open = catchUp
                    ? await db.Orders.IgnoreQueryFilters([QueryFilters.DataScope])
                        .Where(o => o.PartnerId == demo.Partner.Id && o.Status == PartnerOrderStatus.Posted && o.Balance > 0).ToListAsync(cancellationToken)
                    : [];
                for (var day = first; day <= today.AddDays(-1); day = day.AddDays(demo.OrderEveryDays + rnd.Next(-1, 2)))
                {
                    var picks = products.OrderBy(_ => rnd.Next()).Take(rnd.Next(4, 8)).ToList();
                    var lines = picks.Select(p => new PricedOrderLine(
                        p.Id, p.Code, p.Name, p.Category, p.Unit, Math.Max(10, demo.UnitsPerOrder / picks.Count + rnd.Next(-20, 40)), p.Price, p.TaxRate, p.Cost)).ToList();
                    var created = PartnerOrder.Create(snapshot, warehouseId, lines, 0, day, manager, null, migrated: true).Value;
                    created.Post(await DocumentNumbering.NextAsync(db, "PO", branchCode, day.Year, cancellationToken), day.ToDateTime(new TimeOnly(10, 0)).AddHours(-3));
                    db.Orders.Add(created);
                    orders.Add(created);

                    // كل طلبية تُنقل بشحنة (نحو 1٪ من قيمتها، أعلى للمسافات الأبعد)
                    var cost = Math.Round(created.Net * (0.008m + (decimal)rnd.NextDouble() * 0.006m), 0);
                    db.Shipments.Add(Shipment.Create(
                        await DocumentNumbering.NextAsync(db, "SHP", branchCode, day.Year, cancellationToken), [created], day,
                        rnd.Next(2) == 0 ? "نقليات الشمال" : "شركة الإمداد السريع", cost, null, manager).Value);
                }

                // التحصيل: كل طلبية تُسدَّد بعد أجلها + تأخر الشريك المعتاد (إن حلّ موعدها قبل اليوم)؛ في الاستكمال تدخل معها
                // الطلبيات القائمة، ولا يُسدَّد منها شيء قبل بداية الأيام المضافة
                foreach (var order in open.Concat(orders))
                {
                    var payDay = order.DueDate.AddDays(demo.LateDays + rnd.Next(-3, 6));
                    if (payDay < start)
                    {
                        payDay = start.AddDays(rnd.Next(0, 4));
                    }

                    if (payDay >= today)
                    {
                        continue;
                    }

                    var number = await DocumentNumbering.NextAsync(db, "PRC", branchCode, payDay.Year, cancellationToken);
                    var receipt = PartnerReceipt.Create(number, snapshot, order.Balance, rnd.Next(3) == 0 ? "BankTransfer" : "Cheque", null, [(order, order.Balance)], payDay, manager).Value;
                    db.Receipts.Add(receipt);
                }

                // مرتجع تالف/منتهي الصلاحية أحياناً
                foreach (var order in orders.Where((_, i) => i % 5 == 2))
                {
                    var line = order.Lines.First();
                    var returnDay = order.OrderDate.AddDays(rnd.Next(3, 10));
                    if (returnDay >= today)
                    {
                        continue;
                    }

                    var number = await DocumentNumbering.NextAsync(db, "PRT", branchCode, returnDay.Year, cancellationToken);
                    var ret = PartnerReturn.Create(number, order, [new PartnerReturnLineInput(line.ProductId, Math.Max(1, Math.Round(line.Quantity * 0.08m)), rnd.Next(2) == 0)],
                        "تلف أثناء التخزين لدى الشريك", returnDay, manager);
                    if (ret.IsSuccess)
                    {
                        db.Returns.Add(ret.Value);
                    }
                }

                // الحملات: في الاستكمال تتجدد كل 30 يوماً بعد آخر حملة للشريك ما دام لها 10 أيام على الأقل قبل اليوم
                var lastCampaign = catchUp && demo.Campaigns > 0
                    ? await db.Campaigns.IgnoreQueryFilters([QueryFilters.DataScope]).Where(c => c.PartnerId == demo.Partner.Id).MaxAsync(c => (DateOnly?)c.StartDate, cancellationToken)
                    : null;
                var campaignStarts = !catchUp
                    ? Enumerable.Range(0, demo.Campaigns).Select(c => start.AddDays(10 + c * 30)).ToList()
                    : lastCampaign is { } lc
                        ? Enumerable.Range(1, 6).Select(k => lc.AddDays(30 * k)).Where(d => d.AddDays(10) < today).ToList()
                        : [];
                var campaignBase = orders.Count > 0 ? orders.Sum(o => o.Net) : open.Sum(o => o.Net);
                for (var c = 0; c < campaignStarts.Count; c++)
                {
                    var from = campaignStarts[c];
                    var number = await DocumentNumbering.NextAsync(db, "PRM", branchCode, from.Year, cancellationToken);
                    db.Campaigns.Add(PromoCampaign.Create(
                        number, snapshot, c == 0 ? "حملة تذوق في نقاط البيع" : "عرض رفوف ولوحات في الأسواق", from, from.AddDays(20),
                        Math.Max(1000, Math.Round(campaignBase * 0.012m / 1000) * 1000), "حملة في منطقة الشريك بتمويل الشركة", manager).Value);
                }
            }

            // تاريخ منقول: لا أحداث له — الربحية ترحّله عند التشغيل من دليل التوزيع (ProfitBackfill)
            foreach (var entry in db.ChangeTracker.Entries<SmartRep.SharedKernel.Domain.Entity>())
            {
                entry.Entity.ClearDomainEvents();
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }
}
