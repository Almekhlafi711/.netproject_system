using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Infrastructure.Persistence;

/// <summary>
/// تنفيذ <see cref="ISalesUnitOfWork"/>: معاملة واحدة داخل استراتيجية إعادة المحاولة (EnableRetryOnFailure لا يقبل
/// معاملة يبدأها المستخدم إلا داخلها). الرقم الرسمي يُحجز في المعاملة نفسها، فإن فشل أي شيء أُلغي الرقم معه (FR-09).
/// </summary>
internal sealed class SalesUnitOfWork(SalesDbContext db, IOrganizationDirectory organization, SalesClock clock) : ISalesUnitOfWork
{
    private readonly Dictionary<Guid, string> _branchCodes = [];

    public Task<Result<T>> InTransactionAsync<T>(Func<DbTransaction, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await work(transaction.GetDbTransaction());
            if (result.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return result;
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    public async Task<string> NextNumberAsync(string documentType, Guid branchId, CancellationToken cancellationToken)
    {
        if (!_branchCodes.TryGetValue(branchId, out var code))
        {
            code = (await organization.GetBranchAsync(branchId, cancellationToken))?.Code ?? "BR";
            _branchCodes[branchId] = code;
        }

        return await DocumentNumbering.NextAsync(db, documentType, code, clock.Today.Year, cancellationToken);
    }
}
