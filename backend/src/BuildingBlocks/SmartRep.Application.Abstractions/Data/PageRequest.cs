namespace SmartRep.Application.Abstractions.Data;

/// <summary>
/// معاملات الترقيم الموحدة لكل القوائم. الحد الأعلى للصفحة يحمي الخادم
/// من طلب آلاف السجلات دفعة واحدة (OWASP API4: استهلاك الموارد غير المقيد).
/// </summary>
public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize, string? Search = null)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 200;

    public int SafePage => Page < 1 ? 1 : Page;

    public int SafePageSize => PageSize switch
    {
        < 1 => DefaultPageSize,
        > MaxPageSize => MaxPageSize,
        _ => PageSize,
    };

    public int Skip => (SafePage - 1) * SafePageSize;
}
