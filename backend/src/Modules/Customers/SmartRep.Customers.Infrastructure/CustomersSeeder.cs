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
/// مستهدفون وشركاء تجريبيون في صنعاء (بيئة التطوير فقط)، بإحداثيات حقيقية للأحياء لتظهر على الخريطة. أما العملاء فيصلون من
/// الـ ERP بالمزامنة (ADR-0009، F3.6)، وحقولهم المحلية وإسنادهم في أداة بيانات العرض. آمن للتكرار: لا يزرع شيئاً إن وُجد
/// مستهدفون أو شركاء للشركة.
/// </summary>
public sealed class CustomersSeeder(CustomersDbContext db, ICodeGenerator codes, TimeProvider time)
{
    public async Task SeedDemoAsync(
        Guid companyId, Guid branchId, IReadOnlyDictionary<string, Guid> territories, IReadOnlyList<DemoRep> reps, CancellationToken cancellationToken)
    {
        if (await db.TargetCustomers.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == companyId, cancellationToken)
            || await db.Partners.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == companyId, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var byTerritory = reps.GroupBy(r => r.TerritoryCode).ToDictionary(g => g.Key, g => g.ToList());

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
