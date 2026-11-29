namespace SmartRep.Application.Abstractions.Files;

/// <summary>ملف بعد حفظه: مفتاح التخزين (اسم عشوائي لا يكشف شيئاً)، وبصمته، وحجمه.</summary>
public sealed record StoredFile(string StorageKey, string Sha256, long SizeBytes, string ContentType);

/// <summary>نتيجة فحص ملف قبل حفظه.</summary>
public sealed record FileCheck(bool IsValid, string? ContentType, string? Reason);

/// <summary>
/// مخزن الملفات (مرفقات الأرشيف، العهد، صور الزيارات لاحقاً).
/// التنفيذ الحالي محلي على القرص؛ ويمكن استبداله بتخزين سحابي (Azure Blob / S3) دون تغيير أي وحدة.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// يفحص الملف من محتواه الفعلي (التوقيع في أول البايتات) لا من امتداده فقط،
    /// فملف تنفيذي أُعيدت تسميته إلى invoice.pdf يُرفض.
    /// </summary>
    Task<FileCheck> InspectAsync(Stream content, string fileName, CancellationToken cancellationToken);

    Task<StoredFile> SaveAsync(Stream content, string contentType, string category, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
}
