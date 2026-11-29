using Microsoft.EntityFrameworkCore;
using SmartRep.Customers.Application.Abstractions;

namespace SmartRep.Customers.Infrastructure.Persistence;

/// <summary>
/// رموز متسلسلة (C-00001) من جدول التسلسلات المشترك gov.DocumentSequences بعملية MERGE ذرية واحدة،
/// فلا يحصل عميلان على نفس الرمز حتى لو أُنشئا في اللحظة ذاتها. (الفجوة في رموز البيانات المرجعية مقبولة،
/// بخلاف أرقام المستندات المالية التي تُحجز داخل معاملة المستند نفسها.)
/// </summary>
internal sealed class SqlCodeGenerator(CustomersDbContext db) : ICodeGenerator
{
    public async Task<string> NextAsync(Guid companyId, string prefix, int digits, CancellationToken cancellationToken)
    {
        // التسلسل لكل شركة: نستخدم أول 20 حرفاً من معرّفها مكان رمز الفرع، والسنة 0 (تسلسل دائم)
        var scope = companyId.ToString("N")[..20];
        var next = await db.Database.SqlQuery<long>($"""
            MERGE gov.DocumentSequences WITH (HOLDLOCK, UPDLOCK) AS target
            USING (SELECT {prefix} AS DocumentType, {scope} AS BranchCode, 0 AS [Year]) AS source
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

        return $"{prefix}-{next[0].ToString($"D{digits}", System.Globalization.CultureInfo.InvariantCulture)}";
    }
}
