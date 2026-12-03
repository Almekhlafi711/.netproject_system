namespace SmartRep.Application.Abstractions.Directory;

/// <summary>مستودع كما تحتاجه شاشة المستخدمين (لربط أمين المستودع بنطاقه).</summary>
public sealed record DirectoryWarehouse(Guid Id, Guid BranchId, string Code, string Name, bool IsActive);

/// <summary>دليل المخزون للوحدات الأخرى. تنفّذه وحدة المخزون.</summary>
public interface IInventoryDirectory
{
    /// <summary>مستودعات الشركة النشطة (أسماء فقط، بلا أرصدة؛ لا يشترط صلاحية المخزون).</summary>
    Task<IReadOnlyList<DirectoryWarehouse>> GetWarehousesAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>
    /// مستودع في الشركة، نشطاً كان أو موقوفاً، دون مرشح النطاق: للتحقق من نطاق أمين مستودع يسنده مسؤول النظام.
    /// null إن لم يوجد في هذه الشركة أو لم يكن مستودعاً (السيارة موقع لا مستودع).
    /// </summary>
    Task<DirectoryWarehouse?> FindCompanyWarehouseAsync(Guid companyId, Guid warehouseId, CancellationToken cancellationToken);
}
