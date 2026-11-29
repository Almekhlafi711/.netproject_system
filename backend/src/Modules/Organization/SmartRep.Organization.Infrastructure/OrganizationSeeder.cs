using Microsoft.EntityFrameworkCore;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.Organization.Infrastructure;

/// <summary>
/// الزرع الأولي للهيكل التنظيمي عند أول تشغيل: الشركة والفرع الرئيسي.
/// بدونهما لا يمكن إنشاء أول مستخدم (لكل مستخدم شركة يعمل ضمنها).
/// آمن للتكرار: لا يضيف شيئاً إن كانت البيانات موجودة.
/// </summary>
public sealed class OrganizationSeeder(OrganizationDbContext db)
{
    /// <returns>معرّف الشركة ومعرّف الفرع الرئيسي، لتستخدمهما وحدة الهوية في زرع المسؤول الأول.</returns>
    public async Task<(Guid CompanyId, Guid BranchId)> SeedAsync(
        string companyCode,
        string companyName,
        CancellationToken cancellationToken)
    {
        // الزرع يعمل بلا مستخدم مسجّل، فنعطّل مرشح النطاق (وإلا لن يرى أي سجل)
        // نوحّد الرمز قبل الاستعلام (لا داخله) فيُرسَل لـ SQL كمعامل جاهز ويستفيد من الفهرس
        var code = CodeFormat.Normalize(companyCode);
        var company = await db.Companies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

        if (company is null)
        {
            company = Company.Create(companyCode, companyName, taxNumber: null);
            db.Companies.Add(company);
        }

        var branch = await db.Branches.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.CompanyId == company.Id && b.Code == "HQ", cancellationToken);

        if (branch is null)
        {
            branch = Branch.Create(company.Id, "HQ", "المركز الرئيسي", city: null, address: null, phone: null);
            db.Branches.Add(branch);
        }

        await db.SaveChangesAsync(cancellationToken);
        return (company.Id, branch.Id);
    }

    /// <summary>
    /// هيكل تجريبي (بيئة التطوير فقط): ثلاث مناطق بيعية وفريقان، ليُسند إليها المناديب والعملاء التجريبيون.
    /// </summary>
    public async Task<DemoStructure> SeedDemoStructureAsync(Guid companyId, Guid branchId, CancellationToken cancellationToken)
    {
        (string Code, string Name, string Description)[] territories =
        [
            ("T-N", "صنعاء الشمالية", "الحصبة، شملان، مذبح"),
            ("T-S", "صنعاء الجنوبية", "حدة، السبعين، بيت بوس"),
            ("T-C", "وسط صنعاء", "التحرير، باب اليمن، الزبيري"),
        ];

        var territoryIds = new Dictionary<string, Guid>();
        foreach (var (code, name, description) in territories)
        {
            var existing = await db.Territories.IgnoreQueryFilters()
                .FirstOrDefaultAsync(t => t.BranchId == branchId && t.Code == code, cancellationToken);
            if (existing is null)
            {
                existing = Territory.Create(companyId, branchId, code, name, description);
                db.Territories.Add(existing);
            }

            territoryIds[code] = existing.Id;
        }

        (string Code, string Name, string Territory)[] teams =
        [
            ("TM-A", "فريق الشمال", "T-N"),
            ("TM-B", "فريق الجنوب", "T-S"),
        ];

        var teamIds = new Dictionary<string, Guid>();
        foreach (var (code, name, territory) in teams)
        {
            var existing = await db.Teams.IgnoreQueryFilters()
                .FirstOrDefaultAsync(t => t.BranchId == branchId && t.Code == code, cancellationToken);
            if (existing is null)
            {
                existing = Team.Create(companyId, branchId, territoryIds[territory], code, name);
                db.Teams.Add(existing);
            }

            teamIds[code] = existing.Id;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new DemoStructure(territoryIds, teamIds);
    }

    /// <summary>إسناد مشرف لفريق في الزرع التجريبي (بعد إنشاء المستخدمين في وحدة الهوية).</summary>
    public async Task AssignDemoSupervisorAsync(Guid teamId, Guid supervisorUserId, CancellationToken cancellationToken)
    {
        // أول زرع فقط: بعدها يملك مدير المبيعات قرار التكليف، فلا يعيده التشغيل التالي للقيم التجريبية
        var team = await db.Teams.IgnoreQueryFilters().FirstAsync(t => t.Id == teamId, cancellationToken);
        if (team.SupervisorUserId is null)
        {
            team.SyncSupervisor(supervisorUserId);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

/// <summary>معرّفات الهيكل التجريبي حسب الرمز، لتستخدمها بقية الوحدات في زرعها.</summary>
public sealed record DemoStructure(IReadOnlyDictionary<string, Guid> Territories, IReadOnlyDictionary<string, Guid> Teams);
