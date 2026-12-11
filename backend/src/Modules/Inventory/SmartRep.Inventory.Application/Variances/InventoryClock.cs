namespace SmartRep.Inventory.Application.Variances;

/// <summary>يوم العمل بتوقيت الشركة (UTC+3) كبقية الوحدات.</summary>
public static class InventoryClock
{
    public static DateOnly BusinessDay(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(3));
}
