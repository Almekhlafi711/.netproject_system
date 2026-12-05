using Microsoft.EntityFrameworkCore;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Infrastructure;
using SmartRep.Customers.Infrastructure.Persistence;

namespace SmartRep.DemoData;

/// <summary>
/// ما تملكه المنصة من العملاء التجريبيين (D3.5): العملاء العشرون يصلون من مجال العملاء في الـ ERP بالمزامنة (ADR-0009،
/// المسار في <see cref="DemoOrganization"/>) ببياناتهم التجارية وحدودهم وأجلهم وقوائم أسعارهم وحالتهم (بقالة الطموح موقوفة
/// هناك)، وهذا يضبط ما يضبطه مدير المبيعات عليهم في الواقع: الشريحة والمنطقة والموقع المؤكد بإحداثيات أحياء صنعاء لتظهر على
/// الخريطة، ثم إسنادهم للمناديب بتاريخ فيه تحويل سابق ليظهر سجل الإسناد كاملاً، وبدء تعامل كل منهم في شهر سابق (F3.14). آمن
/// للتكرار: لا يمس عملاء ضُبطوا من قبل، ولا تاريخاً معروفاً.
/// </summary>
internal static class DemoCustomers
{
    // بترتيب رموزهم في الـ ERP (C-00001…): الشريحة، المنطقة، خط العرض، خط الطول
    private static readonly (CustomerSegment Segment, string Territory, decimal Lat, decimal Lng)[] Field =
    [
        (CustomerSegment.Wholesale, "T-N", 15.3895m, 44.2068m),
        (CustomerSegment.Retail, "T-N", 15.4123m, 44.1612m),
        (CustomerSegment.Supermarket, "T-N", 15.3982m, 44.1771m),
        (CustomerSegment.HoReCa, "T-N", 15.3861m, 44.2112m),
        (CustomerSegment.Kiosk, "T-N", 15.4171m, 44.1589m),
        (CustomerSegment.Wholesale, "T-N", 15.4012m, 44.1965m),
        (CustomerSegment.Retail, "T-N", 15.3947m, 44.1803m),
        (CustomerSegment.Supermarket, "T-N", 15.3912m, 44.2041m),
        (CustomerSegment.Wholesale, "T-S", 15.3198m, 44.1863m),
        (CustomerSegment.Supermarket, "T-S", 15.3236m, 44.1902m),
        (CustomerSegment.Retail, "T-S", 15.3301m, 44.2063m),
        (CustomerSegment.HoReCa, "T-S", 15.3172m, 44.1838m),
        (CustomerSegment.Institution, "T-S", 15.3268m, 44.2124m),
        (CustomerSegment.Retail, "T-S", 15.3045m, 44.1712m),
        (CustomerSegment.Wholesale, "T-S", 15.3089m, 44.1768m),
        (CustomerSegment.Kiosk, "T-S", 15.3322m, 44.2098m),
        (CustomerSegment.Supermarket, "T-C", 15.3531m, 44.2066m),
        (CustomerSegment.Retail, "T-C", 15.3477m, 44.2142m),
        (CustomerSegment.HoReCa, "T-C", 15.3549m, 44.2081m),
        (CustomerSegment.Institution, "T-C", 15.3424m, 44.1987m),
    ];

    public static async Task SeedAsync(
        IServiceProvider services, Guid companyId, IReadOnlyDictionary<string, Guid> territories, IReadOnlyList<DemoRep> reps, Guid seededBy,
        CancellationToken ct)
    {
        var codes = Enumerable.Range(1, Field.Length).Select(n => $"C-{n:D5}").ToList();
        var db = services.GetRequiredService<CustomersDbContext>();
        var customers = await db.Customers.IgnoreQueryFilters().Include(c => c.Assignments)
            .Where(c => c.CompanyId == companyId && codes.Contains(c.Code))
            .OrderBy(c => c.Code)
            .ToListAsync(ct);
        if (customers.Count != Field.Length)
        {
            throw new InvalidOperationException(
                "لم يصل العملاء من الـ ERP. شغّل المحاكي src/Tools/SmartRep.CompanySimulator وتأكد من إعداد CompanySystems:crm، ثم أعد التشغيل.");
        }

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);

        // F3.14: وصلوا في التحميل الأول بلا تاريخ موثوق من الـ ERP، فبدء تعاملهم غير معروف. يُعطَون بدءاً موزعاً على الأشهر الأربعة
        // والعشرين السابقة، لا الشهر الحالي، كعملاء شركة قائمة؛ فلا يكون أحد منهم «جديد هذا الشهر». ولا يُمس تاريخ معروف
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        for (var i = 0; i < customers.Count; i++)
        {
            if (customers[i].CustomerSince is null)
            {
                var since = thisMonth.AddMonths(-1 - (i * 23 / (customers.Count - 1))).AddDays(i * 7 % 27);
                var recorded = customers[i].RecordCustomerSince(since, today);
                if (recorded.IsFailure)
                {
                    throw new InvalidOperationException(recorded.Error.Message);
                }
            }
        }

        await db.SaveChangesAsync(ct);
        if (customers.Exists(c => c.Latitude is not null || c.Assignments.Count > 0))
        {
            return;
        }

        var byTerritory = reps.GroupBy(r => r.TerritoryCode).ToDictionary(g => g.Key, g => g.ToList());

        for (var i = 0; i < customers.Count; i++)
        {
            var (segment, territory, lat, lng) = Field[i];
            var customer = customers[i];
            var located = customer.UpdateFieldProfile(new CustomerFieldProfile(
                segment, territories[territory], ContactPerson: null, lat, lng, GeofenceMeters: null, Notes: null));
            if (located.IsFailure)
            {
                throw new InvalidOperationException(located.Error.Message);
            }

            // الإسناد: المناديب بالتناوب داخل المنطقة؛ وبعض عملاء الشمال لهم تحويل سابق ليظهر التاريخ، وبعضهم بلا إسناد
            if (!byTerritory.TryGetValue(territory, out var local) || local.Count == 0)
            {
                continue;
            }

            var rep = local[i % local.Count];
            var info = new RepInfo(rep.UserId, rep.Name, rep.TeamId);
            if (i % 4 == 0 && local.Count > 1)
            {
                var previous = local[(i + 1) % local.Count];
                customer.AssignTo(new RepInfo(previous.UserId, previous.Name, previous.TeamId), today.AddDays(-120), now.AddDays(-120),
                    "إسناد أولي", DebtResponsibility.PreviousRep, seededBy, "الزرع التجريبي");
                customer.AssignTo(info, today.AddDays(-30), now.AddDays(-30),
                    "إعادة توزيع المنطقة", DebtResponsibility.NewRep, seededBy, "الزرع التجريبي");
            }
            else if (i % 7 != 6)
            {
                customer.AssignTo(info, today.AddDays(-90), now.AddDays(-90), "إسناد أولي", DebtResponsibility.PreviousRep, seededBy, "الزرع التجريبي");
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
