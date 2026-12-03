using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// تصميم قاعدة البيانات كما تُبنى من الصفر بالـ Migrations على قاعدة الاختبار:
///  - كل schema وجدول وعمود له وصف عربي (MS_Description) مأخوذ من تعليقات الكود، فلا يُضاف عمود بلا توثيق.
///  - قيود CHECK ترفض البيانات المستحيلة حتى لو كُتبت بـ SQL مباشر متجاوزةً الكود.
///  - جداول التدقيق والأرشيف من نوع Ledger للإضافة فقط.
///  - نموذج كل وحدة يطابق آخر Migration فيها، والقراءة بنسخة مثبتة (READ_COMMITTED_SNAPSHOT).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DatabaseDesignTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task EverySchemaTableAndColumn_HasArabicDescription()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(ct);

        var missing = await ReadListAsync(connection, """
            SELECT s.name + N'.' + t.name + ISNULL(N'.' + c.name, N'')
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            CROSS APPLY (SELECT CAST(NULL AS int) AS column_id, CAST(NULL AS sysname) AS name
                         UNION ALL SELECT column_id, name FROM sys.columns WHERE object_id = t.object_id) c
            LEFT JOIN sys.extended_properties ep
                ON ep.class = 1 AND ep.major_id = t.object_id AND ep.minor_id = ISNULL(c.column_id, 0) AND ep.name = N'MS_Description'
            WHERE s.name <> N'hangfire' AND (ep.value IS NULL OR LEN(CAST(ep.value AS nvarchar(4000))) = 0)
            UNION ALL
            SELECT N'schema ' + s.name
            FROM sys.schemas s
            WHERE s.name <> N'hangfire'
              AND EXISTS (SELECT 1 FROM sys.tables t WHERE t.schema_id = s.schema_id)
              AND NOT EXISTS (SELECT 1 FROM sys.extended_properties ep WHERE ep.class = 3 AND ep.major_id = s.schema_id AND ep.name = N'MS_Description');
            """, ct);

        Assert.True(missing.Count == 0, $"كائنات بلا وصف عربي ({missing.Count}): {string.Join(", ", missing)}");
    }

    [Theory]
    [InlineData("sales.InvoiceLines", "UPDATE TOP (1) sales.InvoiceLines SET Quantity = -1")]
    [InlineData("sales.Invoices", "UPDATE TOP (1) sales.Invoices SET Status = N'Unknown'")]
    [InlineData("catalog.DiscountRules", "UPDATE TOP (1) catalog.DiscountRules SET DiscountPercent = 150")]
    [InlineData("crm.Partners", "UPDATE TOP (1) crm.Partners SET ContractEnd = DATEADD(day, -1, ContractStart)")]
    [InlineData("crm.Customers", "UPDATE TOP (1) crm.Customers SET Latitude = 95")]
    [InlineData("planning.RoutePlans", "UPDATE TOP (1) planning.RoutePlans SET EndDate = DATEADD(day, -1, StartDate)")]
    public async Task CheckConstraints_RejectImpossibleData_EvenFromDirectSql(string table, string invalidUpdate)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(ct);
        var rows = await ReadListAsync(connection, $"SELECT TOP (1) CAST(1 AS nvarchar(1)) FROM {table}", ct);
        Assert.True(rows.Count > 0, $"الجدول {table} فارغ في بيانات الاختبار، فلا يمكن التحقق من قيده.");

        // داخل معاملة تُلغى دائماً: الاختبار لا يغيّر بيانات القاعدة حتى لو لم يعمل القيد
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = new SqlCommand(invalidUpdate, connection, transaction);
        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(ct));
        Assert.Equal(547, error.Number); // 547: تعارض مع قيد CHECK
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task AuditLogAndArchiveVersions_AreAppendOnlyLedgerTables()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(ct);
        var ledgers = await ReadListAsync(connection, """
            SELECT s.name + N'.' + t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE t.ledger_type_desc = N'APPEND_ONLY_LEDGER_TABLE' ORDER BY 1
            """, ct);

        Assert.Equal(["gov.ArchiveVersions", "gov.AuditLogs"], ledgers);
    }

    /// <summary>القرار DB-1: القراءة بنسخة مثبتة، فلا تحجب التقارير الطويلة الترحيلَ ولا يحجبها.</summary>
    [Fact]
    public async Task Database_UsesReadCommittedSnapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(ct);
        var value = await ReadListAsync(connection,
            "SELECT CAST(is_read_committed_snapshot_on AS nvarchar(1)) FROM sys.databases WHERE database_id = DB_ID()", ct);

        Assert.Equal(["1"], value);
    }

    /// <summary>
    /// تغيير كيان أو إعداد جدول دون Migration يفشل هنا، في CI، قبل أن يصل إلى قاعدة حقيقية فيظهر خطأ وقت التشغيل.
    /// يكتشف سياقات الوحدات آلياً، فوحدة جديدة تدخل الفحص دون تعديل الاختبار.
    /// </summary>
    [Fact]
    public void EveryModuleModel_MatchesItsLastMigration()
    {
        _ = factory.Server;
        using var scope = factory.Services.CreateScope();

        var contexts = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("SmartRep.", StringComparison.Ordinal) == true)
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(t))
            .Select(t => scope.ServiceProvider.GetService(t))
            .OfType<DbContext>()
            .ToList();

        var pending = contexts
            .Where(db => db.Database.HasPendingModelChanges())
            .Select(db => db.GetType().Name)
            .ToList();

        Assert.True(contexts.Count >= 13, $"وُجد {contexts.Count} سياقاً فقط من سياقات الوحدات الثلاث عشرة.");
        Assert.True(pending.Count == 0, $"نماذج تغيّرت بلا Migration: {string.Join(", ", pending)}");
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        _ = factory.Server; // يضمن أن الخادم أقلع وطبّق الـ Migrations ومزامنة الأوصاف
        var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    private static async Task<List<string>> ReadListAsync(SqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var values = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
