namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// مندوب مبيعات كما يقدّمه مجال المبيعات في نظام الـ ERP (<c>GET /sales/v1/salespersons</c>، ADR-0007): الرمز الذي تُنسب
/// إليه الفواتير والعملاء هناك، وفرعه برمزه. حساب المندوب في المنصة يُربط به واحداً لواحد (قرار الوحدة 2، D1).
/// </summary>
public sealed record SalespersonRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    /// <summary>رمز فرع المندوب في الـ ERP (يطابق رمز الفرع المُزامَن من مجال المحاسبة).</summary>
    public required string BranchCode { get; init; }

    public string? Phone { get; init; }
}
