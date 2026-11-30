using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.Users;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// يصدر توكنات JWT موقَّعة بـ HMAC-SHA256. التوكن يحمل هوية المستخدم ونطاقه وصلاحياته،
/// فيتحقق الخادم من الصلاحية مع كل طلب دون استعلام قاعدة البيانات (سريع ويتوسع جيداً).
/// </summary>
internal sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider) : ITokenService
{
    private readonly JwtOptions _options = options.Value;

    public AccessToken CreateAccessToken(
        AppUser user,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<string> permissions,
        string deviceId,
        TimeSpan lifetime,
        DateTime? permissionsUntilUtc)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var expires = now.Add(lifetime);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Name, user.UserName!),
            new(SmartRepClaimTypes.FullName, user.FullName),

            // معرّف فريد لكل توكن، يفيد في التتبع وفي إمكانية إبطال توكن بعينه مستقبلاً
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(SmartRepClaimTypes.ScopeLevel, ((ScopeLevel)user.ScopeLevel).ToString()),
            new(SmartRepClaimTypes.SecurityStamp, user.SecurityStamp ?? string.Empty),
            new(SmartRepClaimTypes.DeviceId, deviceId),
        };

        AddIfPresent(claims, SmartRepClaimTypes.CompanyId, user.CompanyId);
        AddIfPresent(claims, SmartRepClaimTypes.BranchId, user.BranchId);
        AddIfPresent(claims, SmartRepClaimTypes.TeamId, user.TeamId);
        AddIfPresent(claims, SmartRepClaimTypes.WarehouseId, user.WarehouseId);
        claims.AddRange(roles.Select(r => new Claim("role", r)));
        claims.AddRange(permissions.Select(p => new Claim(SmartRepClaimTypes.Permission, p)));
        if (user.MustChangePassword)
        {
            claims.Add(new Claim(SmartRepClaimTypes.PasswordChangeRequired, "true"));
        }
        if (permissionsUntilUtc is { } until)
        {
            // بالثانية مقرّبة للأسفل: التوكن يسقط عند نهاية الصلاحية أو قبلها بأقل من ثانية، ولا يتجاوزها أبداً
            claims.Add(new Claim(
                SmartRepClaimTypes.PermissionsUntil,
                new DateTimeOffset(until).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(CreateSigningKey(_options.SigningKey), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }

    public string CreateRefreshToken() =>
        // 64 بايت عشوائية من مولّد تشفيري آمن (لا Random العادي القابل للتوقع)
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    public string HashToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal static SymmetricSecurityKey CreateSigningKey(string key) => new(Encoding.UTF8.GetBytes(key));

    private static void AddIfPresent(List<Claim> claims, string type, Guid? value)
    {
        if (value is { } v)
        {
            claims.Add(new Claim(type, v.ToString()));
        }
    }
}
