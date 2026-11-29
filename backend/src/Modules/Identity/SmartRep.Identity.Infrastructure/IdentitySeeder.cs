using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Domain.Users;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Infrastructure;

/// <summary>بيانات المستخدم المطلوب زرعه.</summary>
public sealed record SeedUser(string UserName, string FullName, string Role, ScopeLevel Scope, Guid? BranchId, Guid? TeamId, Guid? WarehouseId = null);

/// <summary>
/// الزرع الأولي للهوية:
///  1) الأدوار الثمانية مع صلاحياتها الافتراضية (تُزرع مرة واحدة؛ تعديلات المسؤول اللاحقة لا تُمسح).
///  2) حساب مسؤول النظام الأول بكلمة مرور من الإعدادات السرية، مع إلزامه بتغييرها.
///  3) حسابات تجريبية لكل دور في بيئة التطوير فقط.
/// </summary>
public sealed class IdentitySeeder(
    UserManager<AppUser> userManager,
    RoleManager<AppRole> roleManager,
    SmartRepIdentityDbContext db,
    TimeProvider timeProvider)
{
    /// <summary>
    /// منح لاحقة لصلاحيات كانت معروفة (مثل صلاحية رُبطت بقرار فعلي بعد زرعها): كل مفتاح يُطبَّق مرة،
    /// ويُسجَّل في جدول الصلاحيات المعروفة نفسه، فإن سحب المسؤول المنحة بعدها لا تعود.
    /// </summary>
    private async Task ApplyGrantRevisionsAsync(List<string> known, CancellationToken cancellationToken)
    {
        var pending = Permissions.GrantRevisions.Where(g => !known.Contains(g.Key)).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        var roles = await db.Roles.Include(r => r.Claims).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var grant in pending)
        {
            var role = roles.FirstOrDefault(r => r.Name == grant.Role);
            if (role is not null && role.Claims.All(c => c.ClaimValue != grant.Permission))
            {
                db.RoleClaims.Add(new AppRoleClaim { RoleId = role.Id, ClaimType = SmartRepClaimTypes.Permission, ClaimValue = grant.Permission });
            }

            db.KnownPermissions.Add(new KnownPermission { Code = grant.Key, AddedAtUtc = now });
            known.Add(grant.Key);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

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

        // 2) الصلاحيات الجديدة فقط (لم يعرفها النظام من قبل) تُمنح لأدوارها الافتراضية.
        //    الصلاحية المعروفة سابقاً لا تُعاد لدور سحبها منه المسؤول.
        var known = await db.KnownPermissions.Select(p => p.Code).ToListAsync(cancellationToken);
        await ApplyGrantRevisionsAsync(known, cancellationToken);
        var newCodes = Permissions.All.Select(p => p.Code).Except(known).ToList();
        if (newCodes.Count == 0)
        {
            return;
        }

        var roles = await db.Roles.Include(r => r.Claims).ToListAsync(cancellationToken);
        foreach (var role in roles)
        {
            if (!Permissions.DefaultRolePermissions.TryGetValue(role.Name!, out var defaults))
            {
                continue;
            }

            foreach (var code in defaults.Intersect(newCodes))
            {
                if (role.Claims.All(c => c.ClaimValue != code))
                {
                    db.RoleClaims.Add(new AppRoleClaim { RoleId = role.Id, ClaimType = SmartRepClaimTypes.Permission, ClaimValue = code });
                }
            }
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.KnownPermissions.AddRange(newCodes.Select(code => new KnownPermission { Code = code, AddedAtUtc = now }));
        await db.SaveChangesAsync(cancellationToken);
    }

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
