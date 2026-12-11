using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Infrastructure.Common.Persistence;

/// <summary>
/// تنفيذ عملية كتابة في معاملة واحدة، وإعادتها كاملة من متتبع نظيف عند تعارض كتابة متزامنة (F5.4): رقم إصدار الصف
/// تغيّر بين القراءة والحفظ (rowversion)، أو أنشأ طلب آخر السطر الفريد نفسه في اللحظة نفسها. الإعادة تقرأ آخر نسخة
/// مثبتة، فتنجح العملية أو تُرفض بقاعدة العمل (رصيد غير كافٍ) لا بتعارض تقني. الرقم الرسمي يُحجز داخل المعاملة نفسها،
/// فالمحاولة الملغاة لا تستهلك رقماً.
/// </summary>
public static class ConflictRetry
{
    /// <summary>عدد المحاولات كلها، الأولى منها. بعدها يُرفع التعارض كما هو (409).</summary>
    public const int MaxAttempts = 3;

    /// <summary>
    /// ينفذ <paramref name="work"/> في معاملة على <paramref name="db"/> داخل استراتيجية إعادة المحاولة للأخطاء العابرة.
    /// النتيجة الفاشلة تلغي المعاملة. <paramref name="uniqueIndexes"/>: الفهارس الفريدة التي يُعد التكرار فيها تعارضاً
    /// متزامناً يُعاد (لا خطأ بيانات)، مثل رصيد واحد لكل صنف في كل موقع.
    /// </summary>
    public static Task<TResult> InTransactionAsync<TResult>(
        DbContext db, Func<IDbContextTransaction, Task<TResult>> work, CancellationToken cancellationToken, params string[] uniqueIndexes)
        where TResult : Result
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                try
                {
                    var result = await work(transaction);
                    if (result.IsFailure)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        db.ChangeTracker.Clear();
                        return result;
                    }

                    await transaction.CommitAsync(cancellationToken);
                    return result;
                }
                catch (DbUpdateException exception) when (attempt < MaxAttempts && IsWriteConflict(exception, uniqueIndexes))
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
            }
        });
    }

    /// <summary>هل الخطأ تعارض كتابة متزامنة تحله إعادة العملية؟</summary>
    public static bool IsWriteConflict(DbUpdateException exception, IReadOnlyCollection<string> uniqueIndexes) =>
        exception is DbUpdateConcurrencyException
        || (exception.InnerException is SqlException { Number: 2601 or 2627 } sql
            && uniqueIndexes.Any(index => sql.Message.Contains(index, StringComparison.OrdinalIgnoreCase)));
}
