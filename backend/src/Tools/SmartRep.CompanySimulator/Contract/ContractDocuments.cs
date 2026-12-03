using Microsoft.OpenApi;
using SmartRep.CompanySimulator.Systems;

namespace SmartRep.CompanySimulator.Contract;

/// <summary>
/// عقد التكامل v1 منشوراً (F0.7): مستند OpenAPI لكل مجال فيه مساراته وحدها (<c>/{system}/v1</c>)، بلا مسارات المحاكاة ولا
/// المسار القديم. هو ما يُعطى لأي جهة تربط نظامها بالمنصة، ويُحفظ في <c>docs/integration/contract/v1</c> ويطابقه اختبار،
/// فلا يختلف المنشور عن السلوك الذي تختبره المنصة. يُقرأ من <c>/openapi/{system}.json</c>.
/// </summary>
public static class ContractDocuments
{
    public const string ApiKeyScheme = "ApiKey";
    public const string BearerScheme = "Bearer";
    public const string ApiKeyHeader = "X-Api-Key";
    public const string IdempotencyHeader = "Idempotency-Key";

    private static readonly Dictionary<string, string> Titles = new(StringComparer.Ordinal)
    {
        ["hr"] = "الموارد البشرية (اختياري)",
        ["accounting"] = "المحاسبة والإعدادات (نواة الـ ERP)",
        ["inventory"] = "المخزون",
        ["crm"] = "العملاء",
        ["sales"] = "المبيعات",
    };

    private const string Principles =
        """
        عقد واحد لكل نظام ERP يُربط بالمنصة الذكية لإدارة المناديب، أياً كان منتجه. ما يملكه الـ ERP تسحبه المنصة، وما تنشئه
        المنصة يُرسل إليه.

        **المصادقة:** مفتاح في الرأس `X-Api-Key`، أو الرأس `Authorization: Bearer <المفتاح>`. يُختار في إعداد المنصة لكل مجال.

        **الجلب (ما تغيّر):** `GET {المورد}?changedSince=&cursor=&limit=` يعيد `{ "items": [...], "nextCursor": "..." | null }`.
        - السجلات مرتبة تصاعدياً بوقت التعديل `modifiedAtUtc` ثم بالمعرّف `externalId`، ولا يتكرر سجل بين الصفحات ولا يُتخطى،
          حتى إن تشارك سجلان الوقت نفسه.
        - `changedSince` (UTC، ISO 8601): ما عُدِّل بعده فقط؛ وبدونه كل السجلات. `cursor`: من `nextCursor` في الصفحة السابقة.
          `limit`: من 1 إلى 1000 (افتراضياً 500). `nextCursor` فارغ في آخر صفحة.
        - المعرّف الخارجي `externalId` ثابت لا يتغير. السجل المعطّل يُعاد بـ `isActive: false` ولا يُحذف.
        - الأوقات UTC، والمبالغ بأربع خانات عشرية.

        **الإرسال:** `POST {المورد}` بالرأس `Idempotency-Key` (معرّف المستند في المنصة). الإرسال الثاني بالمفتاح نفسه يعيد المرجع
        نفسه دون قيد جديد: `{ "reference": "...", "duplicate": true }`. الرفض بسبب المحتوى 400 أو 404 أو 409 أو 422، وغيره يُعاد
        آلياً. تُضاف موارد الإرسال مع وحداتها.

        **الأخطاء:** بصيغة ProblemDetails (RFC 9457). **الفحص:** `GET ping`.
        """;

    /// <summary>مستند لكل مجال، فيه مساراته وتعريف المصادقة.</summary>
    public static IServiceCollection AddContractDocuments(this IServiceCollection services)
    {
        foreach (var system in CompanySystemsMap.Systems)
        {
            var prefix = $"{system}/v1/";
            services.AddOpenApi(system, options =>
            {
                options.ShouldInclude = description =>
                    description.RelativePath?.TrimStart('/').StartsWith(prefix, StringComparison.Ordinal) == true;
                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = $"عقد التكامل v1 — {Titles[system]}",
                        Version = "v1",
                        Description = Principles,
                    };
                    document.Servers = [];
                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.ApiKey,
                        In = ParameterLocation.Header,
                        Name = ApiKeyHeader,
                        Description = "مفتاح الوصول في الرأس X-Api-Key",
                    };
                    document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        Description = "المفتاح نفسه في الرأس Authorization: Bearer",
                    };

                    // متطلبان بديلان: يكفي أحدهما
                    document.Security =
                    [
                        new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(ApiKeyScheme, document)] = [] },
                        new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [] },
                    ];
                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    /// <summary>هل يحمل الطلب المفتاح الصحيح بإحدى الطريقتين؟</summary>
    public static bool IsAuthorized(HttpRequest request, string apiKey) =>
        string.Equals(request.Headers[ApiKeyHeader], apiKey, StringComparison.Ordinal)
        || string.Equals(request.Headers.Authorization, $"Bearer {apiKey}", StringComparison.Ordinal);
}
