using Microsoft.Extensions.Options;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// اتصالات أنظمة الشركة صالحة عند بدء التشغيل (القرار T-3). النظام بلا عنوان «غير مضبوط» وهذا مسموح؛ وكل نظام مذكور
/// يجب أن يكون اسمه معروفاً (خطأ إملائي في اسم القسم يعني نظاماً لا يُزامَن بصمت)، ومحوّله مسجَّلاً، وطريقة مصادقته مما
/// يدعمه محوّله (F0.7). والمضبوط عنوانه مطلق http أو https ومنتهٍ بشرطة مائلة (وإلا سقط آخر جزء من المسار عند ضم مسارات
/// العقد النسبية)، وله مفتاح وصول، ورأس مفتاحه اسم رأس صالح.
/// </summary>
public sealed class CompanySystemsOptionsValidator(IEnumerable<CompanySystemProvider> providers) : IValidateOptions<CompanySystemsOptions>
{
    private readonly Dictionary<string, CompanySystemProvider> _providers =
        providers.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

    public ValidateOptionsResult Validate(string? name, CompanySystemsOptions options)
    {
        var errors = new List<string>();
        foreach (var (system, endpoint) in options.Systems)
        {
            var key = $"{CompanySystemsOptions.SectionName}:{system}";
            if (!SourceSystems.All.Contains(system, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"{key}: نظام غير معروف؛ الأنظمة المعروفة: {string.Join("، ", SourceSystems.All)}.");
                continue;
            }

            if (!_providers.TryGetValue(endpoint.Provider, out var provider))
            {
                errors.Add($"{key}:Provider «{endpoint.Provider}» محوّل غير مسجَّل؛ المحوّلات المسجّلة: {string.Join("، ", _providers.Keys)}.");
            }
            else if (!provider.Supports(endpoint.Auth))
            {
                errors.Add($"{key}:Auth «{endpoint.Auth}» لا يدعمها المحوّل {provider.Name}؛ المتاح: {string.Join("، ", provider.AuthMethods)}.");
            }

            if (endpoint.BaseUrl is null)
            {
                continue;
            }

            if (!endpoint.BaseUrl.IsAbsoluteUri || endpoint.BaseUrl.Scheme is not ("http" or "https"))
            {
                errors.Add($"{key}:BaseUrl يجب أن يكون عنواناً مطلقاً يبدأ بـ http أو https.");
            }
            else if (!endpoint.BaseUrl.AbsolutePath.EndsWith('/'))
            {
                errors.Add($"{key}:BaseUrl يجب أن ينتهي بشرطة مائلة «/».");
            }

            if (string.IsNullOrWhiteSpace(endpoint.ApiKey))
            {
                errors.Add($"{key}:ApiKey غير مضبوط لنظام له عنوان.");
            }

            if (string.Equals(endpoint.Auth, CompanySystemAuth.ApiKey, StringComparison.OrdinalIgnoreCase)
                && !CompanySystemAuth.IsValidHeaderName(endpoint.ApiKeyHeader))
            {
                errors.Add($"{key}:ApiKeyHeader «{endpoint.ApiKeyHeader}» ليس اسم رأس صالحاً (ولـ Authorization استخدم Auth=Bearer).");
            }
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
