using Microsoft.EntityFrameworkCore;

namespace SmartRep.Infrastructure.Common.Persistence;

/// <summary>
/// FR-09: الترقيم الرسمي المتسلسل للمستندات (فواتير، سندات قبض، مرتجعات...).
///
/// المتطلبات: رقم يصدره الخادم لا الهاتف، متسلسل بلا فجوات ولا تكرار، لكل فرع ونوع مستند وسنة.
/// الطريقة: جدول gov.DocumentSequences يحفظ آخر رقم. نحجز السطر بقفل تحديث (UPDLOCK)
/// داخل معاملة حفظ المستند نفسها، فلو فشل حفظ المستند يُلغى الرقم معه ولا تنشأ فجوة،
/// ولو طلب مندوبان رقماً في نفس اللحظة ينتظر الثاني حتى ينتهي الأول.
/// </summary>
public static class DocumentNumbering
{
    /// <summary>
    /// يحجز الرقم التالي. يجب استدعاؤه داخل معاملة مفتوحة على نفس الـ DbContext الذي سيحفظ المستند.
    /// </summary>
    /// <returns>الرقم بصيغة مثل <c>INV-B01-2026-000123</c>.</returns>
    public static async Task<string> NextAsync(
        DbContext context,
        string documentType,
        string branchCode,
        int year,
        CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("يجب حجز رقم المستند داخل معاملة حفظ المستند نفسها.");
        }

        // MERGE مع HOLDLOCK: ينشئ السطر إن لم يوجد ويزيده إن وجد، في عملية ذرية واحدة.
        // FormattableString يحوّل القيم المدمجة إلى معاملات SQL آمنة تلقائياً.
        var next = await context.Database.SqlQuery<long>($"""
            MERGE gov.DocumentSequences WITH (HOLDLOCK, UPDLOCK) AS target
            USING (SELECT {documentType} AS DocumentType, {branchCode} AS BranchCode, {year} AS [Year]) AS source
               ON target.DocumentType = source.DocumentType
              AND target.BranchCode = source.BranchCode
              AND target.[Year] = source.[Year]
            WHEN MATCHED THEN
                UPDATE SET LastNumber = target.LastNumber + 1
            WHEN NOT MATCHED THEN
                INSERT (DocumentType, BranchCode, [Year], LastNumber)
                VALUES (source.DocumentType, source.BranchCode, source.[Year], 1)
            OUTPUT inserted.LastNumber AS [Value];
            """).ToListAsync(cancellationToken);

        return $"{documentType}-{branchCode}-{year}-{next[0]:D6}";
    }
}
