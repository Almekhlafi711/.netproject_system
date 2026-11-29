using Microsoft.EntityFrameworkCore;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Customers.Domain.Prospects;
using SmartRep.Customers.Infrastructure.Persistence;

namespace SmartRep.Customers.Infrastructure;

/// <summary>مندوب تجريبي مع رمز منطقته، لتوزيع العملاء التجريبيين عليه.</summary>
public sealed record DemoRep(Guid UserId, string Name, Guid? TeamId, string TerritoryCode);

/// <summary>
/// عملاء ومستهدفون وشركاء تجريبيون في صنعاء (بيئة التطوير فقط)، بإحداثيات حقيقية للأحياء
/// لتظهر على الخريطة، وبتاريخ إسناد فيه تحويل سابق ليظهر سجل الإسناد كاملاً.
/// آمن للتكرار: لا يزرع شيئاً إن وُجد عملاء للشركة.
/// </summary>
public sealed class CustomersSeeder(CustomersDbContext db, ICodeGenerator codes, TimeProvider time)
{
    // الاسم، الشريحة، المنطقة، الحي، خط العرض، خط الطول، الحد الائتماني، الأجل، قائمة الأسعار
    private static readonly (string Name, CustomerSegment Segment, string Territory, string District, decimal Lat, decimal Lng, decimal Credit, int Days, string PriceList)[] Demo =
    [
        ("مؤسسة النور التجارية", CustomerSegment.Wholesale, "T-N", "الحصبة", 15.3895m, 44.2068m, 3_500_000, 30, "WHL"),
        ("بقالة الوفاء", CustomerSegment.Retail, "T-N", "شملان", 15.4123m, 44.1612m, 250_000, 7, "RTL"),
        ("سوبرماركت المدينة", CustomerSegment.Supermarket, "T-N", "مذبح", 15.3982m, 44.1771m, 1_200_000, 15, "SPM"),
        ("مطعم الريف اليمني", CustomerSegment.HoReCa, "T-N", "الحصبة", 15.3861m, 44.2112m, 300_000, 7, "RTL"),
        ("كشك السعادة", CustomerSegment.Kiosk, "T-N", "شملان", 15.4171m, 44.1589m, 50_000, 0, "RTL"),
        ("مركز الأمانة للمواد الغذائية", CustomerSegment.Wholesale, "T-N", "الجراف", 15.4012m, 44.1965m, 2_800_000, 30, "WHL"),
        ("بقالة الإخلاص", CustomerSegment.Retail, "T-N", "مذبح", 15.3947m, 44.1803m, 180_000, 7, "RTL"),
        ("هايبر الشمال", CustomerSegment.Supermarket, "T-N", "الحصبة", 15.3912m, 44.2041m, 1_600_000, 15, "SPM"),
        ("مؤسسة اليمامة للتجارة", CustomerSegment.Wholesale, "T-S", "حدة", 15.3198m, 44.1863m, 4_000_000, 30, "WHL"),
        ("سوبرماركت حدة", CustomerSegment.Supermarket, "T-S", "حدة", 15.3236m, 44.1902m, 1_400_000, 15, "SPM"),
        ("بقالة الريان", CustomerSegment.Retail, "T-S", "السبعين", 15.3301m, 44.2063m, 200_000, 7, "RTL"),
        ("مقهى الروضة", CustomerSegment.HoReCa, "T-S", "حدة", 15.3172m, 44.1838m, 150_000, 7, "RTL"),
        ("مستشفى الأمل (مقصف)", CustomerSegment.Institution, "T-S", "السبعين", 15.3268m, 44.2124m, 600_000, 30, "SPM"),
        ("بقالة الطموح", CustomerSegment.Retail, "T-S", "بيت بوس", 15.3045m, 44.1712m, 120_000, 0, "RTL"),
        ("مركز الجنوب التجاري", CustomerSegment.Wholesale, "T-S", "بيت بوس", 15.3089m, 44.1768m, 2_200_000, 30, "WHL"),
        ("كشك الصفا", CustomerSegment.Kiosk, "T-S", "السبعين", 15.3322m, 44.2098m, 40_000, 0, "RTL"),
        ("أسواق التحرير", CustomerSegment.Supermarket, "T-C", "التحرير", 15.3531m, 44.2066m, 1_800_000, 15, "SPM"),
        ("بقالة باب اليمن", CustomerSegment.Retail, "T-C", "باب اليمن", 15.3477m, 44.2142m, 160_000, 7, "RTL"),
        ("مطعم الشيباني", CustomerSegment.HoReCa, "T-C", "التحرير", 15.3549m, 44.2081m, 350_000, 7, "RTL"),
        ("مدرسة الثورة (مقصف)", CustomerSegment.Institution, "T-C", "الزبيري", 15.3424m, 44.1987m, 250_000, 30, "RTL"),
    ];

    public async Task SeedDemoAsync(
        Guid companyId, Guid branchId, IReadOnlyDictionary<string, Guid> territories, IReadOnlyList<DemoRep> reps,
        IReadOnlyDictionary<string, Guid> priceLists, Guid seededBy, CancellationToken cancellationToken)
    {
        if (await db.Customers.IgnoreQueryFilters().AnyAsync(c => c.CompanyId == companyId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var byTerritory = reps.GroupBy(r => r.TerritoryCode).ToDictionary(g => g.Key, g => g.ToList());

        for (var i = 0; i < Demo.Length; i++)
        {
            var d = Demo[i];
            var profile = new CustomerProfile(
                d.Name, LegalName: null, d.Segment, territories[d.Territory], ContactPerson: null,
                Phone: $"77{1234500 + (i * 37):D7}", City: "صنعاء", Address: $"{d.District}، صنعاء",
                d.Lat, d.Lng, GeofenceMeters: null, TaxNumber: null, CommercialRegister: null, Notes: null);
            var code = await codes.NextAsync(companyId, "C", 5, cancellationToken);
            var customer = Customer.Create(companyId, branchId, code, profile, d.Credit, d.Days,
                priceLists.TryGetValue(d.PriceList, out var pl) ? pl : null);

            // الإسناد: المناديب بالتناوب داخل المنطقة؛ وبعض عملاء الشمال لهم تحويل سابق ليظهر التاريخ
            if (byTerritory.TryGetValue(d.Territory, out var local) && local.Count > 0)
            {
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

            if (i == 13)
            {
                customer.Suspend("شيك مرتجع — بانتظار التسوية");
            }

            db.Customers.Add(customer);
        }

        // عملاء مستهدفون بانتظار المراجعة، رفعهم المناديب من الميدان
        (string Name, CustomerSegment Segment, string Territory, decimal Lat, decimal Lng, decimal Estimate, string Note)[] prospects =
        [
            ("سوبرماركت الأصبحي الجديد", CustomerSegment.Supermarket, "T-S", 15.2981m, 44.1854m, 900_000, "افتتح حديثاً، يطلب زيارة أسبوعية"),
            ("بقالة النجم", CustomerSegment.Retail, "T-N", 15.4202m, 44.1687m, 150_000, "صاحبها يتعامل حالياً مع منافس"),
            ("مطعم البيت الشامي", CustomerSegment.HoReCa, "T-C", 15.3501m, 44.2033m, 400_000, "يحتاج مياه وعصائر بكميات كبيرة"),
        ];

        for (var i = 0; i < prospects.Length; i++)
        {
            var p = prospects[i];
            var rep = byTerritory.TryGetValue(p.Territory, out var local) && local.Count > 0 ? local[0] : (reps.Count > 0 ? reps[0] : null);
            if (rep is null)
            {
                break;
            }

            db.TargetCustomers.Add(TargetCustomer.Submit(
                companyId, branchId, territories[p.Territory], p.Name, p.Segment, contactPerson: null, phone: $"73{4400100 + i:D7}",
                city: "صنعاء", address: null, p.Lat, p.Lng, p.Estimate, p.Note, new RepInfo(rep.UserId, rep.Name, rep.TeamId), now.AddDays(-i - 1)));
        }

        db.Partners.Add(Partner.Create(companyId, branchId, await codes.NextAsync(companyId, "D", 4, cancellationToken), new PartnerTerms(
                "مؤسسة الرواد للتوزيع", PartnerKind.Distributor, territories["T-C"], "وليد الزهيري", "771000042", "صنعاء", "شارع الزبيري",
                TradeDiscountPercent: 7, PaymentTermDays: 45, CreditLimit: 150_000_000, ContractStart: today.AddMonths(-10), ContractEnd: today.AddMonths(14), Notes: null),
            [new IncentiveTierInput(2000, 0.5m), new IncentiveTierInput(5000, 1), new IncentiveTierInput(8000, 1.5m)]).Value);
        db.Partners.Add(Partner.Create(companyId, branchId, await codes.NextAsync(companyId, "D", 4, cancellationToken), new PartnerTerms(
                "شركة النخبة للإمداد", PartnerKind.Distributor, territories["T-S"], "سامي الحميري", "771000043", "صنعاء", "حدة",
                TradeDiscountPercent: 5, PaymentTermDays: 30, CreditLimit: 40_000_000, ContractStart: today.AddMonths(-11), ContractEnd: today.AddDays(20), Notes: "العقد ينتهي قريباً — مراجعة الشروط"),
            [new IncentiveTierInput(1500, 0.5m), new IncentiveTierInput(3000, 1)]).Value);
        db.Partners.Add(Partner.Create(companyId, branchId, await codes.NextAsync(companyId, "A", 4, cancellationToken), new PartnerTerms(
                "وكالة الأمين التجارية", PartnerKind.Agent, territories["T-N"], "عبدالله الأمين", "771000044", "صنعاء", "الجراف",
                TradeDiscountPercent: 5, PaymentTermDays: 15, CreditLimit: 8_000_000, ContractStart: today.AddMonths(-3), ContractEnd: null, Notes: null),
            [new IncentiveTierInput(1000, 1)]).Value);

        await db.SaveChangesAsync(cancellationToken);
    }
}
