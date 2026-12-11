namespace SmartRep.Inventory.Application.Abstractions;

/// <summary>
/// قفل حصري للمستلم ويوم العمل داخل معاملة الاستلام (القرار 3): يُؤخذ قبل قراءة ما سُوّي آلياً له في اليوم، فلا يتجاوز
/// استلامان متزامنان السقف اليومي معاً. يُفلت مع انتهاء المعاملة.
/// </summary>
public interface IToleranceLock
{
    Task AcquireAsync(Guid receiverId, DateOnly businessDay, CancellationToken cancellationToken);
}
