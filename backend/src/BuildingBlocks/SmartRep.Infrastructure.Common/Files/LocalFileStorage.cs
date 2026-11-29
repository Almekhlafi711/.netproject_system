using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Files;

namespace SmartRep.Infrastructure.Common.Files;

/// <summary>إعدادات مخزن الملفات (قسم "Storage").</summary>
public sealed class FileStorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>المجلد الجذري. يجب أن يكون خارج مجلد الموقع العام (wwwroot) حتى لا تُخدم الملفات مباشرة.</summary>
    public string RootPath { get; init; } = "App_Data/files";

    /// <summary>الحد الأعلى لحجم الملف الواحد بالبايت (10MB افتراضياً).</summary>
    public long MaxFileBytes { get; init; } = 10 * 1024 * 1024;
}

/// <summary>
/// تخزين الملفات على القرص مع إجراءات الحماية التالية (OWASP File Upload Cheat Sheet):
///  1) قائمة سماح لأنواع محددة فقط، يُتحقق منها بتوقيع المحتوى (Magic bytes) لا بالامتداد.
///  2) حد أعلى للحجم.
///  3) اسم التخزين عشوائي تماماً؛ اسم الملف الأصلي لا يُستخدم في المسار أبداً (يمنع Path traversal).
///  4) بصمة SHA-256 لكل ملف تُحفظ مع بياناته لكشف أي تلاعب لاحق.
///  5) الملفات خارج wwwroot، ولا تُنزَّل إلا عبر API يتحقق من الصلاحية.
/// </summary>
public sealed class LocalFileStorage(IOptions<FileStorageOptions> options) : IFileStorage
{
    private readonly FileStorageOptions _options = options.Value;

    // التوقيعات المسموحة: الامتداد ← (نوع المحتوى، البايتات الأولى، الإزاحة)
    private static readonly (string Extension, string ContentType, byte[] Signature, int Offset)[] Allowed =
    [
        (".pdf", "application/pdf", "%PDF"u8.ToArray(), 0),
        (".png", "image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 0),
        (".jpg", "image/jpeg", [0xFF, 0xD8, 0xFF], 0),
        (".jpeg", "image/jpeg", [0xFF, 0xD8, 0xFF], 0),
        (".webp", "image/webp", "WEBP"u8.ToArray(), 8),
        (".mp4", "video/mp4", "ftyp"u8.ToArray(), 4),
    ];

    public async Task<FileCheck> InspectAsync(Stream content, string fileName, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(fileName).ToUpperInvariant();
        var candidates = Allowed.Where(a => a.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidates.Count == 0)
        {
            return new FileCheck(false, null, "النوع غير مسموح. المسموح: PDF، PNG، JPG، WEBP، MP4.");
        }

        if (content.CanSeek && content.Length > _options.MaxFileBytes)
        {
            return new FileCheck(false, null, $"الحجم يتجاوز {_options.MaxFileBytes / (1024 * 1024)} ميغابايت.");
        }

        var header = new byte[16];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        var match = candidates.FirstOrDefault(c =>
            read >= c.Offset + c.Signature.Length && header.AsSpan(c.Offset, c.Signature.Length).SequenceEqual(c.Signature));

        return match.ContentType is null
            ? new FileCheck(false, null, "محتوى الملف لا يطابق امتداده.")
            : new FileCheck(true, match.ContentType, null);
    }

    public async Task<StoredFile> SaveAsync(Stream content, string contentType, string category, CancellationToken cancellationToken)
    {
        // التصنيف (مثل archive) من الكود لا من المستخدم، ومع ذلك نقصره على حروف آمنة
        var safeCategory = new string(category.Where(char.IsAsciiLetterOrDigit).ToArray());
        var now = DateTime.UtcNow;
        var key = $"{safeCategory}/{now:yyyy}/{now:MM}/{Guid.NewGuid():N}";
        var path = ResolvePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        var buffer = new byte[81920];

        await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            int n;
            while ((n = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                size += n;
                if (size > _options.MaxFileBytes)
                {
                    throw new InvalidOperationException("حجم الملف يتجاوز الحد المسموح.");
                }

                sha.AppendData(buffer, 0, n);
                await file.WriteAsync(buffer.AsMemory(0, n), cancellationToken);
            }
        }

        return new StoredFile(key, Convert.ToHexString(sha.GetHashAndReset()), size, contentType);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var path = ResolvePath(storageKey);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
        return Task.FromResult(stream);
    }

    /// <summary>يحوّل المفتاح إلى مسار، ويتأكد أن الناتج داخل المجلد الجذري (دفاع إضافي ضد ../).</summary>
    private string ResolvePath(string storageKey)
    {
        var root = Path.GetFullPath(_options.RootPath);
        var full = Path.GetFullPath(Path.Combine(root, storageKey));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("مسار تخزين غير صالح.");
        }

        return full;
    }
}
