using System.ComponentModel.DataAnnotations;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// إعدادات توقيع التوكنات (قسم "Jwt" في الإعدادات).
/// المفتاح السري لا يُكتب أبداً في appsettings.json، بل في:
///  - التطوير: <c>dotnet user-secrets set "Jwt:SigningKey" "..."</c>
///  - الإنتاج: متغير بيئة <c>Jwt__SigningKey</c> أو خزنة أسرار.
/// يُتحقق منها عند بدء التشغيل (ValidateOnStart)، فلا يعمل الخادم بمفتاح ضعيف أو مفقود.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = null!;

    [Required]
    public string Audience { get; init; } = null!;

    /// <summary>مفتاح HMAC-SHA256: لا يقل عن 32 بايت (256 بت) حسب متطلبات الخوارزمية.</summary>
    [Required]
    [MinLength(32)]
    public string SigningKey { get; init; } = null!;
}
