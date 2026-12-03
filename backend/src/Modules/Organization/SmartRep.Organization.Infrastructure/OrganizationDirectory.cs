using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.Organization.Infrastructure;

/// <summary>
/// تنفيذ عقد <see cref="IOrganizationDirectory"/> للوحدات الأخرى.
/// الاستعلامات تمر بمرشحات النطاق، فلا يحصل مستخدم من وحدة أخرى على فرع خارج نطاقه.
/// </summary>
internal sealed class OrganizationDirectory(OrganizationDbContext db) : IOrganizationDirectory
{
    public Task<DirectoryBranch?> GetBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.Branches.AsNoTracking()
            .Where(b => b.Id == branchId)
            .Select(b => new DirectoryBranch(b.Id, b.CompanyId, b.Code, b.Name, b.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<string> GetBranchCodeAsync(Guid branchId, CancellationToken cancellationToken) =>
        await db.Branches.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(b => b.Id == branchId)
            .Select(b => b.Code)
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException($"الفرع {branchId} غير موجود؛ لا يصدر مستند برقم بلا فرع.");

    public Task<DirectoryTerritory?> GetTerritoryAsync(Guid territoryId, CancellationToken cancellationToken) =>
        db.Territories.AsNoTracking()
            .Where(t => t.Id == territoryId && t.IsActive)
            .Select(t => new DirectoryTerritory(t.Id, t.BranchId, t.Code, t.Name))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetCompanyIdsAsync(CancellationToken cancellationToken) =>
        await db.Companies.IgnoreQueryFilters().AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryBranch>> GetCompanyBranchesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Branches.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(b => b.CompanyId == companyId && b.IsActive)
            .OrderBy(b => b.Code)
            .Select(b => new DirectoryBranch(b.Id, b.CompanyId, b.Code, b.Name, b.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryTeam>> GetCompanyTeamsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await Teams(db.Teams.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(t => t.CompanyId == companyId && t.IsActive).OrderBy(t => t.Code))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryTeam>> GetTeamsAsync(Guid branchId, CancellationToken cancellationToken) =>
        await Teams(db.Teams.AsNoTracking().Where(t => t.BranchId == branchId).OrderBy(t => t.Code)).ToListAsync(cancellationToken);

    public Task<DirectoryTeam?> GetTeamAsync(Guid teamId, CancellationToken cancellationToken) =>
        Teams(db.Teams.AsNoTracking().Where(t => t.Id == teamId)).FirstOrDefaultAsync(cancellationToken);

    public Task<DirectoryBranch?> FindCompanyBranchAsync(Guid companyId, Guid branchId, CancellationToken cancellationToken) =>
        db.Branches.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(b => b.Id == branchId && b.CompanyId == companyId)
            .Select(b => new DirectoryBranch(b.Id, b.CompanyId, b.Code, b.Name, b.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<DirectoryTeam?> FindCompanyTeamAsync(Guid companyId, Guid teamId, CancellationToken cancellationToken) =>
        Teams(db.Teams.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking().Where(t => t.Id == teamId && t.CompanyId == companyId))
            .FirstOrDefaultAsync(cancellationToken);

    // المرشح يُطبَّق قبل الإسقاط إلى السجل (EF لا يترجم شرطاً على خصائص سجل مُنشأ بالمُنشئ)
    private IQueryable<DirectoryTeam> Teams(IQueryable<Domain.Teams.Team> teams) =>
        from t in teams
        join te in db.Territories.AsNoTracking() on t.TerritoryId equals te.Id into territory
        from te in territory.DefaultIfEmpty()
        select new DirectoryTeam(t.Id, t.CompanyId, t.BranchId, t.Code, t.Name, t.TerritoryId, te == null ? null : te.Name, t.SupervisorUserId, t.IsActive);

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var branches = await db.Branches.AsNoTracking()
            .Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Name })
            .ToListAsync(cancellationToken);
        var territories = await db.Territories.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Name })
            .ToListAsync(cancellationToken);

        var teams = await db.Teams.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Name })
            .ToListAsync(cancellationToken);

        return branches.Concat(territories).Concat(teams).ToDictionary(x => x.Id, x => x.Name);
    }
}
