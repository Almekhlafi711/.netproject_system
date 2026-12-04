using Microsoft.Data.SqlClient;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// ما يجري في الخلفية بعد أن ينتهي اختبار: رسائل الـ Outbox في كل وحدة (قيود الربحية من حدث الترحيل، وأثر قرار الاعتماد،
/// وفتح طلبه…). الاختبار الذي يقارن نقطتين مختلفتين على البيانات نفسها (إجمالي الشركة وترتيب مراكزها مثلاً) ينتظر أولاً أن
/// يهدأ ذلك، وإلا قد تُرحَّل فاتورة من اختبار سابق بين القراءتين فيختلفان دون خلل.
/// </summary>
public static class BackgroundWork
{
    // ما زال ينتظر المعالجة: لم يُعالَج ولم يستنفد محاولاته (MaxAttempts في OutboxProcessor). ما استنفدها لن يُعاد.
    private const string PendingMessagesSql = """
        DECLARE @sql nvarchar(max) = N'SELECT 0';
        SELECT @sql = @sql + N' + (SELECT COUNT(*) FROM ' + QUOTENAME(s.name) + N'.OutboxMessages WHERE ProcessedOnUtc IS NULL AND Attempts < 5)'
        FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE t.name = N'OutboxMessages';
        EXEC sp_executesql @sql;
        """;

    /// <summary>ينتظر حتى لا تبقى رسالة تنتظر المعالجة في أي وحدة، في قراءتين متتاليتين (فمعالجة رسالة قد تضيف أخرى).</summary>
    public static async Task SettledAsync(CancellationToken ct)
    {
        var quietReads = 0;
        for (var i = 0; i < 120; i++)
        {
            quietReads = await PendingMessagesAsync(ct) == 0 ? quietReads + 1 : 0;
            if (quietReads == 2)
            {
                return;
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException("بقيت رسائل في الـ Outbox تنتظر المعالجة بعد 30 ثانية.");
    }

    private static async Task<int> PendingMessagesAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(PendingMessagesSql, connection);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }
}
