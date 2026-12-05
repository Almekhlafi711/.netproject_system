namespace SmartRep.Catalog.Application.Products;

/// <summary>
/// هامش الربح وما يُشتق منه. يُحسب للجميع، والخادم يحذفه من الاستجابة لمن لا يملك <c>catalog.cost.read</c> (F3.13،
/// <c>CostDataAttribute</c>)، فلا يحتاج المعالج إلى فحص الصلاحية بنفسه.
/// </summary>
internal static class Margin
{
    /// <summary>هامش الربح من سعر البيع: (السعر − التكلفة) ÷ السعر.</summary>
    public static decimal? Of(decimal? price, decimal cost) =>
        price is > 0 ? Math.Round((price.Value - cost) / price.Value * 100, 1) : null;

    /// <summary>الهامش الذي دونه يُعلَّم الصنف «ضعيف الربحية» في الواجهة.</summary>
    public const decimal LowThreshold = 10;
}
