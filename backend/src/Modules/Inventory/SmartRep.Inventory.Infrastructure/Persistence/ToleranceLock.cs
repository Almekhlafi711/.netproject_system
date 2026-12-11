using Microsoft.EntityFrameworkCore;
using SmartRep.Inventory.Application.Abstractions;

namespace SmartRep.Inventory.Infrastructure.Persistence;

/// <summary>
/// قفل تطبيق حصري في SQL Server (<c>sp_getapplock</c>) بمفتاح المستلم ويوم العمل، مملوك للمعاملة الجارية فيُفلت بانتهائها.
/// الاسم معلن (<see cref="ResourceName"/>) فيمسكه الاختبار نفسه ليثبت التداخل.
/// </summary>
internal sealed class ToleranceLock(InventoryDbContext db) : IToleranceLock
{
    public static string ResourceName(Guid receiverId, DateOnly businessDay) => $"inv.tolerance:{receiverId:N}:{businessDay:yyyyMMdd}";

    public async Task AcquireAsync(Guid receiverId, DateOnly businessDay, CancellationToken cancellationToken)
    {
        var resource = ResourceName(receiverId, businessDay);
        var result = await db.Database.SqlQuery<int>($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000;
            SELECT @result AS [Value];
            """).ToListAsync(cancellationToken);
        if (result is not [>= 0])
        {
            throw new TimeoutException($"تعذّر قفل السقف اليومي للمستلم ({resource}).");
        }
    }
}
