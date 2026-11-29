namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// إعدادات الاتصال بأنظمة الشركة (قسم <c>CompanySystems</c>)، مفتاحها اسم النظام (hr، accounting، inventory، crm، sales).
/// النظام غير المذكور أو بلا عنوان يُعد «غير مضبوط»: لا يُزامَن منه ولا يُرسل إليه، ولا يُعد ذلك خطأ.
/// المفاتيح السرية تأتي من user-secrets أو متغيرات البيئة في الإنتاج، لا من ملفات الإعداد.
/// </summary>
public sealed class CompanySystemsOptions
{
    public const string SectionName = "CompanySystems";

    public Dictionary<string, CompanySystemEndpoint> Systems { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>اتصال نظام واحد.</summary>
public sealed class CompanySystemEndpoint
{
    /// <summary>عنوان العقد لهذا النظام، منتهياً بشرطة مائلة، مثل <c>https://erp.company.com/hr/v1/</c>.</summary>
    public Uri? BaseUrl { get; init; }

    /// <summary>مفتاح الوصول، يُرسل في الرأس <c>X-Api-Key</c>.</summary>
    public string? ApiKey { get; init; }
}
