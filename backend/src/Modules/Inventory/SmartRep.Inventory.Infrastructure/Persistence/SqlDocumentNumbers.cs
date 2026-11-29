using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Inventory.Application.Abstractions;

namespace SmartRep.Inventory.Infrastructure.Persistence;

/// <summary>
/// أرقام مستندات المخزون بصيغة <c>TRF-HQ-2026-000012</c> لكل نوع وفرع وسنة، من جدول التسلسلات المشترك
/// بعملية MERGE ذرية (لا يحصل مستندان على الرقم نفسه ولو أُنشئا في اللحظة ذاتها).
/// </summary>
internal sealed class SqlDocumentNumbers(InventoryDbContext db, IOrganizationDirectory organization, TimeProvider time) : IDocumentNumbers
{
    public async Task<string> NextAsync(string documentType, Guid branchId, CancellationToken cancellationToken)
    {
        var branch = await organization.GetBranchAsync(branchId, cancellationToken);
        var code = branch?.Code ?? "BR";
        var year = time.GetUtcNow().UtcDateTime.AddHours(3).Year;

        var next = await db.Database.SqlQuery<long>($"""
            MERGE gov.DocumentSequences WITH (HOLDLOCK, UPDLOCK) AS target
            USING (SELECT {documentType} AS DocumentType, {code} AS BranchCode, {year} AS [Year]) AS source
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

        return string.Create(CultureInfo.InvariantCulture, $"{documentType}-{code}-{year}-{next[0]:D6}");
    }
}
