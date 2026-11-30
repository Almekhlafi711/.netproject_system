using Microsoft.EntityFrameworkCore;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.Integration.Application.Sync;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.DemoData;

/// <summary>معرّفات الهيكل التجريبي حسب الرمز، لتستخدمها بقية خطوات الزرع.</summary>
public sealed record DemoStructure(
    Guid HqBranchId, IReadOnlyDictionary<string, Guid> Branches, IReadOnlyDictionary<string, Guid> Territories, IReadOnlyDictionary<string, Guid> Teams);

/// <summary>
/// الهيكل التجريبي (نُقل من وحدة الهيكل التنظيمي في الوحدة 1). الشركة والفروع لا تُزرع: تُسحب من مجال المحاسبة في
/// المحاكي بالمزامنة نفسها التي تعمل في الإنتاج (ADR-0007). ثم تُنشأ المناطق والفرق (ملك المنصة) في فرعين، فتصير
/// اختبارات النطاق بين الفروع حقيقية.
/// </summary>
internal static class DemoOrganization
{
    public const string HqCode = "HQ";
    public const string SecondBranchCode = "ADN";

    public static async Task<DemoStructure> SeedAsync(IServiceProvider services, Guid companyId, CancellationToken ct)
    {
        // مسارا الشركة والفروع وحدهما (بترتيبهما)؛ كل وحدة تالية تضيف هنا مساراتها التي يحتاجها عرضها
        var sync = services.GetRequiredService<SyncOrchestrator>();
        foreach (var feed in new[] { SyncFeedCatalog.Names.Company, SyncFeedCatalog.Names.Branches, SyncFeedCatalog.Names.Salespersons })
        {
            await sync.RunForCompanyAsync(companyId, feed, "أداة بيانات العرض", ct);
        }

        var db = services.GetRequiredService<OrganizationDbContext>();
        var branches = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.CompanyId == companyId && b.IsActive)
            .ToDictionaryAsync(b => b.Code, b => b.Id, ct);
        if (!branches.TryGetValue(HqCode, out var hq) || !branches.TryGetValue(SecondBranchCode, out var second))
        {
            throw new InvalidOperationException(
                $"لم تصل الفروع ({HqCode}، {SecondBranchCode}) من الـ ERP. شغّل المحاكي src/Tools/SmartRep.CompanySimulator، وتأكد من " +
                "إعداد CompanySystems:accounting وتطابق Seed:CompanyCode مع رمز الشركة فيه، ثم أعد التشغيل.");
        }

        (Guid Branch, string Code, string Name, string Description)[] territories =
        [
            (hq, "T-N", "صنعاء الشمالية", "الحصبة، شملان، مذبح"),
            (hq, "T-S", "صنعاء الجنوبية", "حدة، السبعين، بيت بوس"),
            (hq, "T-C", "وسط صنعاء", "التحرير، باب اليمن، الزبيري"),
            (second, "T-ADN", "عدن", "المعلا، كريتر، خور مكسر"),
        ];

        var territoryIds = new Dictionary<string, Guid>();
        foreach (var (branch, code, name, description) in territories)
        {
            var existing = await db.Territories.IgnoreQueryFilters()
                .FirstOrDefaultAsync(t => t.BranchId == branch && t.Code == code, ct);
            if (existing is null)
            {
                existing = Territory.Create(companyId, branch, code, name, description);
                db.Territories.Add(existing);
            }

            territoryIds[code] = existing.Id;
        }

        (Guid Branch, string Code, string Name, string Territory)[] teams =
        [
            (hq, "TM-A", "فريق الشمال", "T-N"),
            (hq, "TM-B", "فريق الجنوب", "T-S"),
            (second, "TM-ADN", "فريق عدن", "T-ADN"),
        ];

        var teamIds = new Dictionary<string, Guid>();
        foreach (var (branch, code, name, territory) in teams)
        {
            var existing = await db.Teams.IgnoreQueryFilters()
                .FirstOrDefaultAsync(t => t.BranchId == branch && t.Code == code, ct);
            if (existing is null)
            {
                existing = Team.Create(companyId, branch, territoryIds[territory], code, name);
                db.Teams.Add(existing);
            }

            teamIds[code] = existing.Id;
        }

        await db.SaveChangesAsync(ct);
        return new DemoStructure(hq, branches, territoryIds, teamIds);
    }

    /// <summary>
    /// ربط حسابات المناديب التجريبية بمندوبيها في الـ ERP المحاكي (D1). أول مرة فقط: الحساب المربوط والمندوب المربوط لا يُمسّان.
    /// </summary>
    public static async Task LinkSalespersonsAsync(
        IServiceProvider services, Guid companyId, IReadOnlyDictionary<Guid, string> codeOfUser, CancellationToken ct)
    {
        var db = services.GetRequiredService<SmartRepIdentityDbContext>();
        var salespersons = await db.Salespersons.Where(s => s.CompanyId == companyId).ToListAsync(ct);
        foreach (var (userId, code) in codeOfUser)
        {
            var salesperson = salespersons.FirstOrDefault(s => s.Code == code);
            if (salesperson is { UserId: null } && salespersons.All(s => s.UserId != userId))
            {
                salesperson.LinkTo(userId);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>إسناد مشرف لفريق أول مرة فقط: بعدها يملك مدير المبيعات قرار التكليف، فلا يعيده التشغيل التالي.</summary>
    public static async Task AssignSupervisorAsync(IServiceProvider services, Guid teamId, Guid supervisorUserId, CancellationToken ct)
    {
        var db = services.GetRequiredService<OrganizationDbContext>();
        var team = await db.Teams.IgnoreQueryFilters().FirstAsync(t => t.Id == teamId, ct);
        if (team.SupervisorUserId is null)
        {
            team.SyncSupervisor(supervisorUserId);
            await db.SaveChangesAsync(ct);
        }
    }
}
