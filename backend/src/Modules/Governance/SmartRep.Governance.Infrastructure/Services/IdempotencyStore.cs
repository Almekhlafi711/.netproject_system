using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.Governance.Domain.Records;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Governance.Infrastructure.Services;

/// <summary>
/// حجز مفاتيح عدم التكرار في القاعدة (NFR-12، F7.1). كل خطوة جملة SQL واحدة مشروطة برمز الإيجار، فلا يكتب طلب فوق حجز
/// استولى عليه غيره: الحجز إدراج يحميه الفهرس الفريد (المستخدم، المفتاح)، والاستيلاء والادعاء والإكمال تحديثات مشروطة.
/// </summary>
internal sealed class IdempotencyStore(GovernanceDbContext db, TimeProvider timeProvider) : IIdempotencyStore
{
    /// <summary>مدة كافية لتغطية أي إعادة إرسال بعد انقطاع الشبكة في الميدان.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromHours(48);

    /// <summary>
    /// إيجار التنفيذ: أطول بكثير من أطول عملية مفتاحية (ثوانٍ)، وقصير بما يكفي لاستئناف طلب توقف خادمه قبل الالتزام.
    /// انتهاء الإيجار وحده لا يسمح بتنفيذين ملتزمين: ادعاء صاحب الإيجار القديم يفشل داخل معاملته.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    private const string Table = "[gov].[IdempotentRequests]";

    public async Task<Reservation> ReserveAsync(Guid userId, string key, string requestPath, string requestHash, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var id = SequentialGuid.New();
            var token = Guid.NewGuid();
            try
            {
                await ExecuteAsync(
                    $"""
                    INSERT INTO {Table} (Id, UserId, [Key], RequestPath, RequestHash, State, LeaseToken, LeaseExpiresAtUtc, CreatedAtUtc, ExpiresAtUtc)
                    VALUES (@id, @user, @key, @path, @hash, @state, @token, @lease, @now, @expires)
                    """,
                    cancellationToken,
                    ("id", id), ("user", userId), ("key", key), ("path", requestPath), ("hash", requestHash), ("state", nameof(IdempotencyState.InProgress)),
                    ("token", token), ("lease", now.Add(Lease)), ("now", now), ("expires", now.Add(Retention)));
                return new Reservation(ReservationOutcome.Started, id, token, null, TimeSpan.Zero);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                // المفتاح محجوز: نقرأ حجزه ونقرر
            }

            var existing = await db.IdempotentRequests.AsNoTracking()
                .Where(r => r.UserId == userId && r.Key == key)
                .Select(r => new { r.Id, r.RequestPath, r.RequestHash, r.State, r.LeaseToken, r.LeaseExpiresAtUtc, r.StatusCode, r.ResponseBody, r.ExpiresAtUtc })
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is null)
            {
                continue; // حُذف بين الإدراج والقراءة (انتهت صلاحيته): نحاول الحجز من جديد
            }

            if (existing.ExpiresAtUtc <= now)
            {
                // حجز انتهت صلاحيته كلها ولم يُحذف بعد: المفتاح يُعامل طلباً جديداً
                if (await RenewAsync(existing.Id, existing.LeaseToken, token, requestPath, requestHash, now, cancellationToken))
                {
                    return new Reservation(ReservationOutcome.Started, existing.Id, token, null, TimeSpan.Zero);
                }

                continue;
            }

            if (!string.Equals(existing.RequestPath, requestPath, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(existing.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase))
            {
                return Reservation.Reused();
            }

            if (existing.State == IdempotencyState.Completed)
            {
                return Reservation.Replayed(new IdempotentResponse(existing.StatusCode ?? 200, existing.ResponseBody));
            }

            if (existing.LeaseExpiresAtUtc > now)
            {
                return Reservation.Busy(existing.LeaseExpiresAtUtc - now);
            }

            // انتهى الإيجار ولم يكتمل: توقف صاحبه. نستولي عليه برمز جديد (مشروطاً بالرمز القديم، فيفوز مستولٍ واحد)
            var taken = await ExecuteAsync(
                $"UPDATE {Table} SET LeaseToken = @token, LeaseExpiresAtUtc = @lease WHERE Id = @id AND LeaseToken = @old AND State <> @completed",
                cancellationToken,
                ("token", token), ("lease", now.Add(Lease)), ("id", existing.Id), ("old", existing.LeaseToken),
                ("completed", nameof(IdempotencyState.Completed)));
            if (taken == 1)
            {
                var outcome = existing.State == IdempotencyState.Committed ? ReservationOutcome.CommittedWithoutResponse : ReservationOutcome.Started;
                return new Reservation(outcome, existing.Id, token, null, TimeSpan.Zero);
            }
        }

        // تنافس مستمر على المفتاح نفسه: نطلب الانتظار بدل التنفيذ
        return Reservation.Busy(TimeSpan.FromSeconds(1));
    }

    public async Task ClaimAsync(Guid id, Guid token, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"UPDATE {Table} SET State = @committed WHERE Id = @id AND LeaseToken = @token AND State = @inProgress";
        AddParameters(command, ("committed", nameof(IdempotencyState.Committed)), ("id", id), ("token", token), ("inProgress", nameof(IdempotencyState.InProgress)));
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            throw new IdempotencyLeaseLostException();
        }
    }

    public Task CompleteAsync(Guid id, Guid token, IdempotentResponse response, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return ExecuteAsync(
            $"""
            UPDATE {Table} SET State = @completed, StatusCode = @status, ResponseBody = @body, CompletedAtUtc = @now
            WHERE Id = @id AND LeaseToken = @token AND State <> @completed
            """,
            cancellationToken,
            ("completed", nameof(IdempotencyState.Completed)), ("status", response.StatusCode), ("body", (object?)response.Body ?? DBNull.Value),
            ("now", now), ("id", id), ("token", token));
    }

    public Task ReleaseAsync(Guid id, Guid token, CancellationToken cancellationToken) =>
        ExecuteAsync(
            $"DELETE FROM {Table} WHERE Id = @id AND LeaseToken = @token AND State = @inProgress",
            cancellationToken, ("id", id), ("token", token), ("inProgress", nameof(IdempotencyState.InProgress)));

    /// <summary>حذف المفاتيح المنتهية. تستدعيه مهمة Hangfire مجدولة يومياً.</summary>
    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return await db.IdempotentRequests.Where(r => r.ExpiresAtUtc <= now).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<bool> RenewAsync(
        Guid id, Guid oldToken, Guid token, string requestPath, string requestHash, DateTime now, CancellationToken cancellationToken) =>
        await ExecuteAsync(
            $"""
            UPDATE {Table} SET RequestPath = @path, RequestHash = @hash, State = @state, LeaseToken = @token, LeaseExpiresAtUtc = @lease,
                StatusCode = NULL, ResponseBody = NULL, CreatedAtUtc = @now, CompletedAtUtc = NULL, ExpiresAtUtc = @expires
            WHERE Id = @id AND LeaseToken = @old AND ExpiresAtUtc <= @now
            """,
            cancellationToken,
            ("path", requestPath), ("hash", requestHash), ("state", nameof(IdempotencyState.InProgress)), ("token", token), ("lease", now.Add(Lease)),
            ("now", now), ("expires", now.Add(Retention)), ("id", id), ("old", oldToken)) == 1;

    /// <summary>جملة مستقلة على اتصال سياق الحوكمة (خارج أي معاملة عمل): الحجز يُرى فور كتابته.</summary>
    private async Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            AddParameters(command, parameters);
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void AddParameters(DbCommand command, params (string Name, object Value)[] parameters)
    {
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
