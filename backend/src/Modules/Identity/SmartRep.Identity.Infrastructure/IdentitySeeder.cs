using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Users;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Infrastructure;

/// <summary>بيانات المستخدم المطلوب زرعه.</summary>
public sealed record SeedUser(string UserName, string FullName, string Role, ScopeLevel Scope, Guid? BranchId, Guid? TeamId, Guid? WarehouseId = null);

/// <summary>
/// الزرع الأولي للهوية:
///  1) الأدوار الثمانية، وصلاحياتها الأساسية مطابقة للكود تماماً في كل تشغيل (ADR-0006): يُضاف الناقص ويُحذف الزائد،
///     فلا تنحرف صلاحيات أي وظيفة عن الوثيقة المعتمدة. حاجة موظف بعينه فوق وظيفته تُمنح له صلاحية إضافية.
///  2) حساب مسؤول النظام الأول بكلمة مرور من الإعدادات السرية، مع إلزامه بتغييرها.
///  3) حسابات تجريبية لكل دور في بيئة التطوير فقط.
/// </summary>
public sealed partial class IdentitySeeder(
    UserManager<AppUser> userManager,
    RoleManager<AppRole> roleManager,
    SmartRepIdentityDbContext db,
    ISecurityStampCache stampCache,
    ILogger<IdentitySeeder> logger)
{
    public async Task SeedRolesAsync(CancellationToken cancellationToken)
    {
        // 1) إنشاء الأدوار الناقصة (أول تشغيل، أو دور جديد أُضيف للوثيقة)
        foreach (var (roleName, arabicName) in Roles.ArabicNames)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new AppRole { Id = SequentialGuid.New(), Name = roleName, ArabicName = arabicName, IsSystem = true });
            }
        }

        // 2) مطابقة صلاحيات كل دور مع الكود. دور غير معرّف في الكود لا يحمل أي صلاحية.
        var roles = await db.Roles.Include(r => r.Claims).ToListAsync(cancellationToken);
        var changedRoles = new List<Guid>();
        foreach (var role in roles)
        {
            var desired = Permissions.DefaultRolePermissions.TryGetValue(role.Name!, out var defaults)
                ? defaults.ToHashSet(StringComparer.Ordinal)
                : [];
            var current = role.Claims.Where(c => c.ClaimType == SmartRepClaimTypes.Permission).ToList();
            var removed = current.Where(c => !desired.Contains(c.ClaimValue!)).ToList();
            var added = desired.Except(current.Select(c => c.ClaimValue!), StringComparer.Ordinal).ToList();
            if (removed.Count == 0 && added.Count == 0)
            {
                continue;
            }

            db.RoleClaims.RemoveRange(removed);
            db.RoleClaims.AddRange(added.Select(code => new AppRoleClaim { RoleId = role.Id, ClaimType = SmartRepClaimTypes.Permission, ClaimValue = code }));
            changedRoles.Add(role.Id);
            List<string> removedCodes = [.. removed.Select(c => c.ClaimValue!)];
            LogRoleSynced(role.Name!, added, removedCodes);
        }

        if (changedRoles.Count == 0)
        {
            return;
        }

        // من تغيّرت صلاحيات وظيفته تُبطل توكناته القائمة، فيأخذ الصلاحيات الجديدة في طلبه التالي لا بعد انتهاء توكنه.
        // وتُبطل بصمته المخزنة مؤقتاً كذلك، وإلا رُفض توكنه الجديد بالبصمة القديمة حتى تنتهي مدة التخزين
        var members = await db.Users.Where(u => u.UserRoles.Any(ur => changedRoles.Contains(ur.RoleId))).ToListAsync(cancellationToken);
        members.ForEach(m => m.SecurityStamp = Guid.NewGuid().ToString("N"));
        await db.SaveChangesAsync(cancellationToken);
        foreach (var member in members)
        {
            await stampCache.InvalidateAsync(member.Id, cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Role {Role} permissions synced with code. Added: {Added}. Removed: {Removed}")]
    private partial void LogRoleSynced(string role, IReadOnlyList<string> added, IReadOnlyList<string> removed);

    /// <summary>ينشئ المستخدم إن لم يكن موجوداً. يُعيد false إن كان موجوداً مسبقاً.</summary>
    public async Task<bool> EnsureUserAsync(SeedUser seed, Guid companyId, string password, bool mustChangePassword)
    {
        if (await userManager.FindByNameAsync(seed.UserName) is not null)
        {
            return false;
        }

        var user = new AppUser
        {
            Id = SequentialGuid.New(),
            UserName = seed.UserName,
            FullName = seed.FullName,
            CompanyId = companyId,
            BranchId = seed.BranchId,
            TeamId = seed.TeamId,
            WarehouseId = seed.WarehouseId,
            ScopeLevel = (int)seed.Scope,
            MustChangePassword = mustChangePassword,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"تعذر إنشاء المستخدم {seed.UserName}: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }

        await userManager.AddToRoleAsync(user, seed.Role);
        return true;
    }

    public Task<bool> AnyUserExistsAsync(CancellationToken cancellationToken) => db.Users.AnyAsync(cancellationToken);

    /// <summary>معرّف مستخدم باسم دخوله (يحتاجه الزرع التجريبي لربط المناديب بالعملاء).</summary>
    public async Task<Guid?> FindUserIdAsync(string userName) => (await userManager.FindByNameAsync(userName))?.Id;
}
