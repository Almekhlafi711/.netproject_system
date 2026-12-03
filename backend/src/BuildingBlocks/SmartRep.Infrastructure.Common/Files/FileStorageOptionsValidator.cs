using Microsoft.Extensions.Options;

namespace SmartRep.Infrastructure.Common.Files;

/// <summary>إعدادات مخزن الملفات صالحة قبل أول رفع (القرار T-3).</summary>
public sealed class FileStorageOptionsValidator : IValidateOptions<FileStorageOptions>
{
    /// <summary>سقف معقول لملف واحد؛ حد جسم الطلب في Kestrel 10MB أصلاً.</summary>
    public const long MaxAllowedFileBytes = 100L * 1024 * 1024;

    public ValidateOptionsResult Validate(string? name, FileStorageOptions options)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(options.RootPath))
        {
            errors.Add("Storage:RootPath فارغ: حدد مجلد حفظ المرفقات.");
        }

        if (options.MaxFileBytes is <= 0 or > MaxAllowedFileBytes)
        {
            errors.Add($"Storage:MaxFileBytes يجب أن يكون بين 1 و{MaxAllowedFileBytes} بايت.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
