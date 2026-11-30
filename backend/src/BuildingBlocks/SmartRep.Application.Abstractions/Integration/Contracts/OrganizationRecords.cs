namespace SmartRep.Application.Abstractions.Integration.Contracts;

/// <summary>
/// ملف الشركة كما يقدّمه مجال المحاسبة في نظام الـ ERP (<c>GET /accounting/v1/company</c>، ADR-0007): سجل واحد. الرقم
/// الضريبي هو ما يُطبع على الفواتير الرسمية، فمصدره الـ ERP وحده.
/// </summary>
public sealed record CompanyRecord : ExternalRecord
{
    /// <summary>رمز الشركة في الـ ERP. أول ربط يشترط مطابقته لرمز التثبيت (<c>Seed:CompanyCode</c>) حتى لا تُربط بشركة أخرى.</summary>
    public required string Code { get; init; }

    public required string Name { get; init; }

    public string? TaxNumber { get; init; }
}

/// <summary>
/// فرع كما يقدّمه مجال المحاسبة في نظام الـ ERP (<c>GET /accounting/v1/branches</c>، ADR-0007)، برمز مركز تكلفته. رمز
/// الفرع يدخل في الترقيم الرسمي للمستندات، فيُقبل بحروف لاتينية وأرقام وشرطة فقط.
/// </summary>
public sealed record BranchRecord : ExternalRecord
{
    public required string Code { get; init; }

    public required string Name { get; init; }

    public string? City { get; init; }

    public string? Address { get; init; }

    public string? Phone { get; init; }

    /// <summary>رمز مركز التكلفة المحاسبي للفرع (تُحمَّل عليه تكاليفه وإيراداته في الـ ERP).</summary>
    public string? CostCenterCode { get; init; }
}
