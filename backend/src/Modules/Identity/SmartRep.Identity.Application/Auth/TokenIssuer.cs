using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Application.Auth;

/// <summary>
/// منطق إصدار زوج التوكنات (وصول + تجديد) المشترك بين الدخول والتجديد.
/// في كل إصدار نقرأ الأدوار والصلاحيات من القاعدة من جديد، فأي تعديل على صلاحيات المستخدم
/// يصل إليه خلال دقائق (عند انتهاء توكن الوصول القصير) دون حاجة لإعادة الدخول.
/// </summary>
public sealed class TokenIssuer(
    IIdentityDbContext db,
    ITokenService tokenService,
    IPolicyProvider policies,
    TimeProvider timeProvider)
{
    /// <returns>النتيجة للعميل، ومعرّف توكن التجديد الجديد (لربط التوكن القديم به عند التدوير).</returns>
    public async Task<(AuthResult Result, Guid RefreshTokenId)> IssueAsync(
        AppUser user,
        string deviceId,
        Guid familyId,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var accessMinutes = await policies.GetIntAsync(PolicyKeys.AccessTokenMinutes, 15, cancellationToken);
        var refreshDays = await policies.GetIntAsync(PolicyKeys.RefreshTokenDays, 7, cancellationToken);

        var roles = await db.UserRoles
            .Where(ur => ur.UserId == user.Id)
            .Select(ur => ur.Role.Name!)
            .ToListAsync(cancellationToken);

        var permissions = await db.UserRoles
            .Where(ur => ur.UserId == user.Id)
            .SelectMany(ur => ur.Role.Claims)
            .Where(c => c.ClaimType == SmartRepClaimTypes.Permission)
            .Select(c => c.ClaimValue!)
            .Distinct()
            .ToListAsync(cancellationToken);

        var accessToken = tokenService.CreateAccessToken(user, roles, permissions, deviceId, TimeSpan.FromMinutes(accessMinutes));

        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshToken = new RefreshToken
        {
            Id = SequentialGuid.New(),
            UserId = user.Id,
            TokenHash = tokenService.HashToken(rawRefreshToken),
            FamilyId = familyId,
            DeviceId = deviceId,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(refreshDays),
            CreatedByIp = ipAddress,
        };
        db.RefreshTokens.Add(refreshToken);

        var profile = new UserProfile(
            user.Id,
            user.UserName!,
            user.FullName,
            roles,
            permissions,
            ((ScopeLevel)user.ScopeLevel).ToString(),
            user.CompanyId,
            user.BranchId,
            user.TeamId,
            user.WarehouseId,
            user.MustChangePassword);

        var result = new AuthResult(accessToken.Token, accessToken.ExpiresAtUtc, rawRefreshToken, refreshToken.ExpiresAtUtc, profile);
        return (result, refreshToken.Id);
    }
}
