using System.Globalization;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Events;
using SmartRep.Application.Abstractions.Notifications;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Domain.PriceLists;

namespace SmartRep.Catalog.Application.PriceLists;

/// <summary>
/// D3.1: خفّض الـ ERP أسعاراً تحت حدودها المحلية، فصار الحد هو السعر الجديد؛ يُنبَّه من يضبط الحدود (بالصلاحية لا باسم
/// الدور) بالأصناف وحدودها السابقة، ليعيد ضبطها إن أراد. يُستدعى من الـ Outbox بعد حفظ المزامنة.
/// </summary>
internal sealed class PricesBelowMinimumAlert(IUserDirectory users, INotifier notifier) : IDomainEventHandler<PricesBelowMinimumEvent>
{
    private const int ListedItems = 10;

    public async Task Handle(PricesBelowMinimumEvent domainEvent, CancellationToken cancellationToken)
    {
        var people = await users.GetCompanyUsersAsync(domainEvent.CompanyId, cancellationToken);
        var recipients = people.Where(u => u.Has(Permissions.Catalog.PricesManage)).Select(u => u.Id).ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        var items = domainEvent.Items.Take(ListedItems).Select(i => string.Create(
            CultureInfo.InvariantCulture, $"{i.ProductCode}: الحد {i.PreviousMinPrice:0.##} صار {i.Price:0.##}"));
        var more = domainEvent.Items.Count > ListedItems ? $" و{domainEvent.Items.Count - ListedItems} غيرها" : string.Empty;

        await notifier.NotifyAsync(
            recipients,
            new NotificationMessage(
                "catalog.price-below-minimum",
                $"أسعار من الـ ERP دون الحد الأدنى في قائمة {domainEvent.Name} ({domainEvent.Code})",
                $"صار الحد الأدنى هو السعر الجديد لهذه الأصناف حتى تضبطه: {string.Join("، ", items)}{more}.",
                NotificationLevel.Warning,
                "catalog.price-lists",
                new Dictionary<string, string> { ["id"] = domainEvent.PriceListId.ToString() }),
            cancellationToken);
    }
}
