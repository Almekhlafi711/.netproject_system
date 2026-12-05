using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Catalog.Application.Products;

/// <summary>
/// التكلفة حساسة (S1): تظهر وما يُشتق منها (الهامش، «دون التكلفة») لمن يملك قراءة الربحية وحده، فلا يراها المندوب. صلاحية
/// المخزون لا تكفي لأن المندوب يملكها ليرى رصيد سيارته.
/// </summary>
internal static class CostVisibility
{
    public static bool CanSeeCost(this ICurrentUser user) => user.HasPermission(Permissions.Profitability.Read);
}

internal static class Margin
{
    /// <summary>هامش الربح من سعر البيع: (السعر − التكلفة) ÷ السعر.</summary>
    public static decimal? Of(decimal? price, decimal cost) =>
        price is > 0 ? Math.Round((price.Value - cost) / price.Value * 100, 1) : null;

    /// <summary>الهامش الذي دونه يُعلَّم الصنف «ضعيف الربحية» في الواجهة.</summary>
    public const decimal LowThreshold = 10;
}
