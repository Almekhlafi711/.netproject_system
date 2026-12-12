using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// أدوات مشتركة لاختبارات البيع على SQL Server: زيارة مفتوحة ثم إغلاق الرحلة، وطلب مفتاحي، واستعلام مباشر في القاعدة،
/// و«بوابة» قفل تُمسك سطراً أو قفلاً تطبيقياً حتى يثبت أن الطلبات المطلوبة تنتظر عندها (تداخل مضبوط لا بالمصادفة).
/// </summary>
public static class SalesTestKit
{
    public sealed record Customer(Guid Id, double? Latitude, double? Longitude);

    public sealed record Day(List<Customer> Customers);

    public sealed record CatalogItem(Guid ProductId, decimal VanQuantity);

    public sealed record SellCatalog(List<CatalogItem> Items);

    public sealed record ClosingPreview(decimal ExpectedCash);

    public sealed record InvoiceResult(Guid Id, string? Number, string Status);

    /// <summary>رحلة وزيارة مفتوحة لعميل في خطة اليوم، ثم إغلاق الرحلة بالنقد المتوقع، فلا تبقى رحلة مفتوحة لاختبار آخر.</summary>
    public static async Task InVisitAsync(HttpClient rep, Func<Guid, Guid, Task> work, CancellationToken ct, int customerIndex = 0)
    {
        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        var customer = day!.Customers.Where(c => c.Latitude.HasValue).Skip(customerIndex).First();
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 8.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = at }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK, await visit.Content.ReadAsStringAsync(ct));
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);
        try
        {
            await work(customer.Id, visitId);
        }
        catch
        {
            // فشل الاختبار: تُلغى فواتيره المعلّقة وتُغلق رحلته دون تأكيد، فيظهر سبب الفشل الأصلي ولا تبقى رحلة مفتوحة لغيره
            await CloseAsync(rep, visitId, cancelPending: true, ct);
            throw;
        }

        (await CloseAsync(rep, visitId, cancelPending: false, ct)).ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpStatusCode> CloseAsync(HttpClient rep, Guid visitId, bool cancelPending, CancellationToken ct)
    {
        if (cancelPending)
        {
            using var pending = await rep.GetFromJsonAsync<JsonDocument>("/api/v1/sales/invoices?status=PendingApproval&pageSize=100", ct);
            foreach (var invoice in pending!.RootElement.GetProperty("items").EnumerateArray())
            {
                await rep.PostAsync($"/api/v1/sales/invoices/{invoice.GetProperty("id").GetGuid()}/cancel", null, ct);
            }
        }

        await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "Sale" }, ct);
        var preview = await rep.GetFromJsonAsync<ClosingPreview>("/api/v1/field/me/closing", ct);
        return (await rep.PostAsJsonAsync("/api/v1/field/me/closing", new { actualCash = preview!.ExpectedCash }, ct)).StatusCode;
    }

    /// <summary>بيع نقدي أو آجل بسطر واحد، بمعرّف مستند يولّده الجهاز.</summary>
    public static object Sale(Guid documentId, Guid customerId, Guid productId, decimal quantity, string payment = "Cash", decimal discount = 0) =>
        new { documentId, customerId, paymentType = payment, lines = new[] { new { productId, quantity, discountPercent = discount } }, notes = (string?)null };

    public static async Task<HttpResponseMessage> PostKeyedAsync(HttpClient client, string url, object body, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, ct);
    }

    public static Task<HttpResponseMessage> PostKeyedAsync(HttpClient client, string url, object body, CancellationToken ct) =>
        PostKeyedAsync(client, url, body, Guid.NewGuid().ToString(), ct);

    public static Task<Guid> VanAsync(string userName, CancellationToken ct) =>
        ScalarAsync<Guid>(
            "SELECT l.Id FROM inv.Locations l JOIN [identity].Users u ON u.Id = l.RepId WHERE l.Kind = 'Van' AND u.UserName = @u", ct, ("u", userName));

    public static Task<Guid> UserIdAsync(string userName, CancellationToken ct) =>
        ScalarAsync<Guid>("SELECT Id FROM [identity].Users WHERE UserName = @u", ct, ("u", userName));

    public static Task<decimal> QuantityAsync(Guid locationId, Guid productId, CancellationToken ct) =>
        ScalarAsync<decimal>(
            "SELECT ISNULL(SUM(Quantity), 0) FROM inv.Balances WHERE LocationId = @l AND ProductId = @p", ct, ("l", locationId), ("p", productId));

    public static async Task ShouldMatchMovementsAsync(Guid locationId, Guid productId, CancellationToken ct)
    {
        var movements = await ScalarAsync<decimal>(
            "SELECT ISNULL(SUM(Quantity), 0) FROM inv.Movements WHERE LocationId = @l AND ProductId = @p", ct, ("l", locationId), ("p", productId));
        (await QuantityAsync(locationId, productId, ct)).ShouldBe(movements);
    }

    public static async Task<T> ScalarAsync<T>(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(ct);
        return result is null or DBNull ? default! : (T)result;
    }

    public static async Task<int> ExecuteAsync(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// بوابة تداخل: جلسة الاختبار تأخذ قفلاً (سطر رصيد بـ UPDLOCK/HOLDLOCK، أو قفلاً تطبيقياً حصرياً) في معاملة مفتوحة، ثم
    /// تنتظر حتى يظهر في sys.dm_exec_requests العدد المطلوب من الطلبات عالقاً خلفها، ثم تُفلت. القراءة بنسخة
    /// READ_COMMITTED_SNAPSHOT لا تنتظر القفل، فيقرأ الطلبان النسخة نفسها ثم يتصادمان عند الكتابة.
    /// </summary>
    public sealed class Gate : IAsyncDisposable
    {
        private readonly SqlConnection _connection;
        private readonly SqlTransaction _transaction;
        private readonly int _spid;
        private bool _released;

        private Gate(SqlConnection connection, SqlTransaction transaction, int spid)
        {
            _connection = connection;
            _transaction = transaction;
            _spid = spid;
        }

        /// <summary>قفل على سطر رصيد صنف في موقع (أو مكانه في الفهرس الفريد إن لم يوجد).</summary>
        public static Task<Gate> OnBalanceAsync(Guid locationId, Guid productId, CancellationToken ct) =>
            OpenAsync(
                "SELECT Quantity FROM inv.Balances WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE LocationId = @l AND ProductId = @p",
                ct, ("l", locationId), ("p", productId));

        /// <summary>قفل تطبيقي حصري باسم المورد نفسه الذي يأخذه الخادم (مثل ائتمان عميل).</summary>
        public static Task<Gate> OnAppLockAsync(string resource, CancellationToken ct) =>
            OpenAsync(
                "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; SELECT @r",
                ct, ("name", resource));

        private static async Task<Gate> OpenAsync(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
        {
            var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
            await connection.OpenAsync(ct);
            var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await using (var hold = new SqlCommand(sql, connection, transaction))
            {
                foreach (var (name, value) in parameters)
                {
                    hold.Parameters.AddWithValue(name, value);
                }

                await hold.ExecuteScalarAsync(ct);
            }

            await using var me = new SqlCommand("SELECT @@SPID", connection, transaction);
            var spid = Convert.ToInt32(await me.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
            return new Gate(connection, transaction, spid);
        }

        /// <summary>ينتظر حتى يعلق خلف البوابة <paramref name="count"/> طلبات (مباشرة أو في سلسلة)، أو تنتهي المهلة.</summary>
        public async Task<bool> WaitForAsync(int count, CancellationToken ct, params Task[] watch)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline && !watch.Any(t => t.IsCompleted))
            {
                var waiting = await ScalarAsync<int>(
                    """
                    WITH chain AS (
                        SELECT session_id FROM sys.dm_exec_requests WHERE blocking_session_id = @spid
                        UNION ALL
                        SELECT r.session_id FROM sys.dm_exec_requests r JOIN chain c ON r.blocking_session_id = c.session_id)
                    SELECT COUNT(*) FROM chain
                    """, ct, ("spid", _spid));
                if (waiting >= count)
                {
                    return true;
                }

                await Task.Delay(25, ct);
            }

            return false;
        }

        public async Task ReleaseAsync()
        {
            if (!_released)
            {
                _released = true;
                await _transaction.RollbackAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await ReleaseAsync();
            await _transaction.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
