using System.Text.Json.Serialization.Metadata;
using Asp.Versioning;
using Microsoft.OpenApi;
using SmartRep.Infrastructure.Common.Security;

namespace SmartRep.Api.Extensions;

/// <summary>توثيق الـ API (OpenAPI) وإصداراته.</summary>
internal static class DocumentationExtensions
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        // إصدارات الـ API عبر الرابط (/api/v1/...). عند تغيير غير متوافق نضيف v2 بجانب v1
        // فلا تتعطل التطبيقات القديمة على هواتف المناديب التي لم تُحدَّث بعد
        services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'V";
                options.SubstituteApiVersionInUrl = true;
            })

            // مستند OpenAPI مستقل لكل إصدار (v1، v2...) يُولَّد تلقائياً من مكتبة الإصدارات
            .AddOpenApi(options =>
            {
                // نوعان بالاسم نفسه في وحدتين لا يُدمجان في نموذج واحد (F3.11)
                options.Document.CreateSchemaReferenceId = new UniqueSchemaIds().Create;

                // حقل التكلفة لا يُرسل لمن لا يملك catalog.cost.read (F3.13): اختياري في العقد بوصف يقول ذلك، فتعامله
                // الواجهة المولَّدة على أنه قد يغيب
                options.Document.AddSchemaTransformer((schema, context, _) =>
                {
                    if (context.JsonPropertyInfo is { } property && CostDataFilter.IsCost(property))
                    {
                        schema.Description = CostDataFilter.Description;
                    }
                    else if (context.JsonPropertyInfo is null && context.JsonTypeInfo.Kind == JsonTypeInfoKind.Object && schema.Required is { Count: > 0 } required)
                    {
                        foreach (var cost in context.JsonTypeInfo.Properties.Where(CostDataFilter.IsCost))
                        {
                            required.Remove(cost.Name);
                        }
                    }

                    return Task.CompletedTask;
                });
                options.Document.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = "SmartRep API",
                        Version = document.Info?.Version ?? "v1",
                        Description = "المنصة الذكية لإدارة وتتبع المناديب وتحليل الربحية. " +
                                      "كل الأخطاء تُعاد بصيغة ProblemDetails (RFC 9457) مع رمز الخطأ والسبب بالعربية.",
                    };

                    // تعريف المصادقة بالـ Bearer token ليظهر زر «Authorize» في صفحة التوثيق
                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        Description = "توكن الوصول من POST /api/v1/auth/login",
                    };
                    document.Security =
                    [
                        new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] },
                    ];
                    return Task.CompletedTask;
                });
            });

        return services;
    }
}
