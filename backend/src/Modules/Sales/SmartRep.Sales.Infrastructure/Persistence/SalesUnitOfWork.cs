using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Web;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Infrastructure.Persistence;

/// <summary>
/// تنفيذ <see cref="ISalesUnitOfWork"/>: معاملة واحدة داخل استراتيجية إعادة المحاولة (EnableRetryOnFailure لا يقبل
/// معاملة يبدأها المستخدم إلا داخلها)، وتُعاد عند تعارض كتابة متزامنة (<see cref="ConflictRetry"/>). الرقم الرسمي يُحجز
/// في المعاملة نفسها، فإن فشل أي شيء أُلغي الرقم معه (FR-09).
/// </summary>
internal sealed class SalesUnitOfWork(SalesDbContext db, IOrganizationDirectory organization, SalesClock clock, IdempotencyScope idempotency) : ISalesUnitOfWork
{
    /// <summary>فهرس «رصيد واحد لكل صنف في كل موقع» في وحدة المخزون: تكراره يعني أن طلباً آخر أنشأ السطر في اللحظة نفسها.</summary>
    private const string StockBalanceIndex = "IX_Balances_LocationId_ProductId";

    private readonly Dictionary<Guid, string> _branchCodes = [];

    public Task<Result<T>> InTransactionAsync<T>(Func<DbTransaction, Task<Result<T>>> work, CancellationToken cancellationToken) =>
        // البيع والمرتجع يكتبان رصيد السيارة في المعاملة نفسها (IVanStock)، والسند يكتب رصيد الفاتورة: تعارض متزامن على
        // أي منهما يعيد العملية كاملة بآخر نسخة مثبتة، ولا يصل المستخدم 409 (F5.4)
        ConflictRetry.InTransactionAsync(
            db,
            async transaction =>
            {
                var result = await work(transaction.GetDbTransaction());

                // F7.1: الطلب المفتاحي يدّعي حجزه في المعاملة نفسها قبل التزامها؛ إن استولى عليه طلب آخر أُلغي كل شيء
                if (result.IsSuccess)
                {
                    await idempotency.ClaimAsync(transaction.GetDbTransaction(), cancellationToken);
                }

                return result;
            },
            cancellationToken,
            [StockBalanceIndex, .. SalesDocuments.UniqueIndexes]);

    public async Task LockAsync(string resource, CancellationToken cancellationToken)
    {
        var result = await db.Database.SqlQuery<int>($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000;
            SELECT @result AS [Value];
            """).ToListAsync(cancellationToken);
        if (result is not [>= 0])
        {
            throw new TimeoutException($"تعذّر أخذ القفل {resource}.");
        }
    }

    public async Task<string> NextNumberAsync(string documentType, Guid branchId, CancellationToken cancellationToken)
    {
        if (!_branchCodes.TryGetValue(branchId, out var code))
        {
            code = await organization.GetBranchCodeAsync(branchId, cancellationToken);
            _branchCodes[branchId] = code;
        }

        return await DocumentNumbering.NextAsync(db, documentType, code, clock.Today.Year, cancellationToken);
    }
}
