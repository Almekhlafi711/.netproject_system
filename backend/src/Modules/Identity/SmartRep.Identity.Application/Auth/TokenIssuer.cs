using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Access;
using SmartRep.Identity.Domain.Tokens;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Application.Auth;

/// <summary>
/// منطق إصدار زوج التوكنات (وصول + تجديد) المشترك بين الدخول والتجديد.
/// في كل إصدار نقرأ الأدوار والصلاحيات الفعلية (الأساسية + الإضافية السارية) من القاعدة من جديد.
/// وعمر توكن الوصول لا يتجاوز أقرب نهاية مدة صلاحية إضافية، فتسقط الصلاحية المنتهية في لحظتها من الجلسة.
/// </summary>
public sealed class TokenIssuer(
    IIdentityDbContext db,
    EffectivePermissions effectivePermissions,
    ITokenService tokenService,
    IPolicyProvider policies,
    TimeProvider timeProvider)
{
    /// <summary>أدنى عمر لتوكن وصول (دقة انتهاء JWT بالثانية). الدقة الفعلية يضمنها قيد نهاية الصلاحيات في التوكن.</summary>
    private static readonly TimeSpan MinimumLifetime = TimeSpan.FromSeconds(1);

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

        var access = await effectivePermissions.OfUserAsync(user.Id, cancellationToken);
        var roles = access.Roles;
        var permissions = access.Permissions;

        var lifetime = TimeSpan.FromMinutes(accessMinutes);
        if (access.EarliestExpiryUtc is { } expiry && expiry - now < lifetime)
        {
            lifetime = expiry - now > MinimumLifetime ? expiry - now : MinimumLifetime;
        }

        var accessToken = tokenService.CreateAccessToken(user, roles, permissions, deviceId, lifetime, access.EarliestExpiryUtc);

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
