using Microsoft.Data.SqlClient;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// F5.3 (BR-09، الهدف 1.3 رقم 4): القاعدة نفسها تحمي دفتر المخزون، لا الكود وحده. أي مسار يتجاوز <c>StockLedger.Post</c>
/// (SQL مباشر، أداة، خلل لاحق) يُرفض: لا رصيد سالب، ولا حركة صفرية، ولا تعديل لحركة ولا حذف لها، ولو بحساب المدير.
/// كل محاولة داخل معاملة تُلغى، فلا يُفسد فشلُ الاختبار بيانات غيره.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryLedgerGuardTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task NegativeBalance_IsRejectedByTheDatabase()
    {
        var error = await AttemptAsync("UPDATE TOP (1) inv.Balances SET Quantity = -1", TestContext.Current.CancellationToken);
        error.ShouldNotBeNull().ShouldContain("CK_Balances_Quantity");
    }

    [Fact]
    public async Task ZeroMovement_IsRejectedByTheDatabase()
    {
        // نسخة من حركة قائمة بكل أعمدتها، بمعرّف جديد وكمية صفر
        const string sql = """
            DECLARE @cols nvarchar(max) = (SELECT STRING_AGG(QUOTENAME(name), ',') WITHIN GROUP (ORDER BY column_id)
                FROM sys.columns WHERE object_id = OBJECT_ID(N'inv.Movements'));
            DECLARE @vals nvarchar(max) = (SELECT STRING_AGG(CASE name WHEN 'Id' THEN 'NEWID()' WHEN 'Quantity' THEN '0' ELSE QUOTENAME(name) END, ',')
                WITHIN GROUP (ORDER BY column_id) FROM sys.columns WHERE object_id = OBJECT_ID(N'inv.Movements'));
            EXEC(N'INSERT INTO inv.Movements (' + @cols + N') SELECT TOP (1) ' + @vals + N' FROM inv.Movements');
            """;
        var error = await AttemptAsync(sql, TestContext.Current.CancellationToken);
        error.ShouldNotBeNull().ShouldContain("CK_Movements_Quantity");
    }

    [Theory]
    [InlineData("UPDATE TOP (1) inv.Movements SET Quantity = Quantity + 1")]
    [InlineData("DELETE TOP (1) FROM inv.Movements")]
    public async Task Movements_CannotBeChangedOrDeleted(string sql)
    {
        var error = await AttemptAsync(sql, TestContext.Current.CancellationToken);
        error.ShouldNotBeNull().ShouldContain("inv.Movements");
    }

    /// <summary>ينفّذ الأمر داخل معاملة تُلغى دائماً، ويعيد رسالة خطأ القاعدة أو null إن قُبل.</summary>
    private async Task<string?> AttemptAsync(string sql, CancellationToken ct)
    {
        _ = factory.Server; // الخادم أقلع وطبّق الـ Migrations وزرع بيانات العرض (أرصدة وحركات)
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await using var command = new SqlCommand(sql, connection, transaction);
            var affected = await command.ExecuteNonQueryAsync(ct);
            affected.ShouldBeGreaterThan(0, "الأمر لم يمس أي سطر، فلا يثبت شيئاً");
            return null;
        }
        catch (SqlException ex)
        {
            return ex.Message;
        }
        finally
        {
            if (transaction.Connection is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
        }
    }
}
