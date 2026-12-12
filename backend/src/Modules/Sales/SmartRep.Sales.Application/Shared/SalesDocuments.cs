using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SmartRep.Sales.Domain;

namespace SmartRep.Sales.Application.Shared;

/// <summary>
/// هوية المستند التجاري (F7.1): المعرّف يولّده الجهاز ويبقى ثابتاً مع كل إعادة للمستند نفسه وإن تغيّر مفتاح الطلب،
/// والبصمة تُحسب في الخادم من محتوى الأمر دون المعرّف. المعرّف نفسه بالبصمة نفسها ومن المستخدم نفسه يعيد المستند الأول؛
/// وبغيرها يُرفض (<see cref="SalesErrors.DocumentIdReused"/>). وتطابق محتوى مستندين بمعرّفين مختلفين لا يجعلهما تكراراً.
/// </summary>
public static class SalesDocuments
{
    /// <summary>فهارس القيد الفريد (الشركة، المعرّف): تكرارها في معاملتين متزامنتين يعيد العملية فتجد الأولى (ConflictRetry).</summary>
    public static readonly string[] UniqueIndexes =
        ["IX_Invoices_CompanyId_DocumentId", "IX_Receipts_CompanyId_DocumentId", "IX_Returns_CompanyId_DocumentId"];

    /// <summary>البصمة من <paramref name="content"/>: الأمر بعد تصفير معرّفه، فلا تدخلها إلا البيانات التجارية.</summary>
    internal static DocumentIdentity Identity<T>(Guid documentId, T content)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(content);
        return new DocumentIdentity(documentId, Convert.ToHexStringLower(SHA256.HashData(json)));
    }

    /// <summary>المستند الموجود بالمعرّف نفسه يُعاد فقط لمن أنشأه وبالمحتوى نفسه.</summary>
    internal static bool IsSame(Guid ownerId, string? sourceHash, Guid userId, DocumentIdentity identity) =>
        ownerId == userId && string.Equals(sourceHash, identity.SourceHash, StringComparison.Ordinal);
}
