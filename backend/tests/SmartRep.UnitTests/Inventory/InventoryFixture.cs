using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;

namespace SmartRep.UnitTests.Inventory;

/// <summary>مواقع وأصناف ومستخدمون مشتركون بين اختبارات المخزون.</summary>
internal static class InventoryFixture
{
    public static readonly DateTime Now = new(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc);
    public static readonly Guid CompanyId = Guid.NewGuid();
    public static readonly Guid BranchId = Guid.NewGuid();
    public static readonly Guid RepId = Guid.NewGuid();
    public static readonly Actor Keeper = new(Guid.NewGuid(), "أمين المستودع");
    public static readonly Actor Rep = new(RepId, "المندوب");
    public static readonly Actor Supervisor = new(Guid.NewGuid(), "المشرف");
    public static readonly ProductRef Water = new(Guid.NewGuid(), "P-001", "مياه 330 مل", 1_200m);
    public static readonly ProductRef Juice = new(Guid.NewGuid(), "P-002", "عصير 250 مل", 900m);

    public static StockLocation Warehouse() => StockLocation.Warehouse(CompanyId, BranchId, "wh-1", "مستودع المركز");

    public static StockLocation Van() => StockLocation.Van(CompanyId, BranchId, "van-1", "سيارة 1", RepId, Rep.Name, Guid.NewGuid(), "12345");

    public static DocumentRef Doc(string kind = "Transfer") => new(kind, Guid.NewGuid(), $"{kind[..3].ToUpperInvariant()}-0001");
}
