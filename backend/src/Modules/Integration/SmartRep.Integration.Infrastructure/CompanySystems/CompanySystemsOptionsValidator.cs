using Microsoft.Extensions.Options;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// اتصالات أنظمة الشركة صالحة عند بدء التشغيل (القرار T-3). النظام بلا عنوان «غير مضبوط» وهذا مسموح؛ أما المضبوط فيجب
/// أن يكون اسمه معروفاً (خطأ إملائي في اسم القسم يعني نظاماً لا يُزامَن بصمت)، وعنوانه مطلقاً http أو https ومنتهياً
/// بشرطة مائلة (وإلا سقط آخر جزء من المسار عند ضم مسارات العقد النسبية)، وله مفتاح وصول.
/// </summary>
public sealed class CompanySystemsOptionsValidator : IValidateOptions<CompanySystemsOptions>
{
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
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
