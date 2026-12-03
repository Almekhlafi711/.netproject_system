namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// محوّل مسجَّل لأنظمة الشركة (F0.7): اسمه الذي يُختار به في الإعداد <c>CompanySystems:{system}:Provider</c>، وطرق المصادقة
/// التي يدعمها. يُسجَّل بـ <see cref="CompanySystemsRegistration.AddCompanySystemProvider{TAdapter}"/>، ويجتاز اختبارات
/// التوافق قبل استخدامه (docs/integration/README.md).
/// </summary>
public sealed record CompanySystemProvider(string Name, IReadOnlyList<string> AuthMethods)
{
    public bool Supports(string auth) => AuthMethods.Contains(auth, StringComparer.OrdinalIgnoreCase);
}
