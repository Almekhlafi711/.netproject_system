using System.Reflection;
using System.Text.RegularExpressions;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.ArchitectureTests;

/// <summary>
/// F3.13: التكلفة والهامش وما يُشتق منهما لا يصلان إلا لمن يملك <c>catalog.cost.read</c>، والخادم يحذف كل حقل عليه
/// <see cref="CostDataAttribute"/>. هذا الاختبار يمنع الحقل الجديد المنسي: كل حقل في استجابة استعلام أو أمر يحمل اسمه
/// تكلفة أو هاماً أو ربحاً أو قيمة مخزون، إما معلَّم وإما مذكور هنا بسبب أنه ليس تكلفة صنف.
/// </summary>
public sealed partial class CostDataTests
{
    /// <summary>ليست تكلفة صنف ولا هامشاً: مصروفات القناة يسجلها مدير المبيعات بنفسه، أو رمز، أو قيمة سياسة.</summary>
    private static readonly Dictionary<string, string> NotProductCost = new(StringComparer.Ordinal)
    {
        ["ShipmentRow.Cost"] = "تكلفة الشحنة: مصروف نقل يسجله مدير المبيعات بنفسه",
        ["CampaignRow.Cost"] = "تكلفة الحملة الترويجية: مصروف يسجله مدير المبيعات بنفسه",
        ["DistributionOverview.ShippingCost"] = "مصروفات الشحن للفترة: يسجلها مدير المبيعات بنفسه",
        ["DistributionOverview.PromotionCost"] = "مصروفات الترويج للفترة: يسجلها مدير المبيعات بنفسه",
        ["BranchResponse.CostCenterCode"] = "رمز مركز التكلفة المحاسبي للفرع، لا مبلغ",
        ["PolicyResponse.Value"] = "قيمة سياسة (حد أو نسبة أو مدة)، لا قيمة مخزون",
    };

    /// <summary>نقاط الربحية كلها مغلقة دون <c>catalog.cost.read</c> (ProfitabilityEndpoints)، فلا تُعلَّم حقولها واحداً واحداً.</summary>
    private const string GatedModule = "Profitability";

    [Theory]
    [MemberData(nameof(LayerTests.Modules), MemberType = typeof(LayerTests))]
    public void EveryCostOrMarginInAResponse_IsMarkedCostData(string module)
    {
        if (module == GatedModule)
        {
            return;
        }

        var unmarked = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();
        foreach (var response in Responses(LayerTests.Load($"SmartRep.{module}.Application")))
        {
            Walk(response, seen, unmarked);
        }

        unmarked.ExceptWith(NotProductCost.Keys);
        unmarked.ShouldBeEmpty($"حقول تكلفة أو هامش في استجابات {module} بلا [property: CostData]");
    }

    [Fact]
    public void TheExemptions_StillExist()
    {
        // استثناء لحقل حُذف أو أُعيدت تسميته يجب أن يُحذف معه، فلا تبقى القائمة أوسع من حاجتها
        var all = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var module in LayerTests.Modules.Select(m => m.Data))
        {
            var seen = new HashSet<Type>();
            foreach (var response in Responses(LayerTests.Load($"SmartRep.{module}.Application")))
            {
                Walk(response, seen, all);
            }
        }

        NotProductCost.Keys.Where(k => !all.Contains(k)).ShouldBeEmpty();
    }

    private static IEnumerable<Type> Responses(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(IQuery<>) || i.GetGenericTypeDefinition() == typeof(ICommand<>)))
            .Select(i => i.GetGenericArguments()[0])
            .Distinct();

    private static void Walk(Type type, HashSet<Type> seen, SortedSet<string> found)
    {
        if (type.IsArray)
        {
            Walk(type.GetElementType()!, seen, found);
            return;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                Walk(argument, seen, found);
            }
        }

        if (type.Namespace?.StartsWith("SmartRep.", StringComparison.Ordinal) != true || type.IsEnum || !seen.Add(type))
        {
            return;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.IsDefined(typeof(CostDataAttribute), inherit: false))
            {
                continue;
            }

            if (CostName().IsMatch(property.Name))
            {
                found.Add($"{type.Name}.{property.Name}");
            }

            Walk(property.PropertyType, seen, found);
        }
    }

    [GeneratedRegex("Cost|Margin|Profit|^(Value|TotalValue|WarehouseValue|VanValue|InTransitValue|VarianceValue)$")]
    private static partial Regex CostName();
}
