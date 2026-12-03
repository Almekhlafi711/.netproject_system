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

/// <summary>اتصال نظام واحد: بأي محوّل يُخاطَب، وأين، وكيف يصادَق.</summary>
public sealed class CompanySystemEndpoint
{
    /// <summary>
    /// المحوّل الذي يخاطب هذا النظام (F0.7). الافتراضي <c>http-v1</c>: عقد التكامل v1 عبر HTTP، ويكفي أي نظام يلتزم
    /// بالعقد المنشور. نظام لا يلتزم به يُكتب له محوّل ويُختار هنا باسمه، دون تغيير في الكود.
    /// </summary>
    public string Provider { get; init; } = HttpCompanySystemsClient.ProviderName;

    /// <summary>عنوان العقد لهذا النظام، منتهياً بشرطة مائلة، مثل <c>https://erp.company.com/hr/v1/</c>.</summary>
    public Uri? BaseUrl { get; init; }

    /// <summary>
    /// طريقة المصادقة مع النظام (F0.7)، مما يدعمه المحوّل المختار: <c>ApiKey</c> (الافتراضي) يرسل المفتاح في الرأس
    /// <see cref="ApiKeyHeader"/>، و<c>Bearer</c> يرسله في <c>Authorization: Bearer</c>.
    /// </summary>
    public string Auth { get; init; } = CompanySystemAuth.ApiKey;

    /// <summary>مفتاح الوصول.</summary>
    public string? ApiKey { get; init; }

    /// <summary>رأس المفتاح مع <c>Auth=ApiKey</c>: <c>X-Api-Key</c> كما في العقد، ويُغيَّر لنظام يقرؤه من رأس آخر.</summary>
    public string ApiKeyHeader { get; init; } = CompanySystemAuth.DefaultApiKeyHeader;
}
