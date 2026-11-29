namespace SmartRep.Application.Abstractions.Directory;

/// <summary>مستودع كما تحتاجه شاشة المستخدمين (لربط أمين المستودع بنطاقه).</summary>
public sealed record DirectoryWarehouse(Guid Id, Guid BranchId, string Code, string Name);

/// <summary>دليل المخزون للوحدات الأخرى. تنفّذه وحدة المخزون.</summary>
public interface IInventoryDirectory
{
    /// <summary>مستودعات الشركة النشطة (أسماء فقط، بلا أرصدة؛ لا يشترط صلاحية المخزون).</summary>
    Task<IReadOnlyList<DirectoryWarehouse>> GetWarehousesAsync(Guid companyId, CancellationToken cancellationToken);
}
