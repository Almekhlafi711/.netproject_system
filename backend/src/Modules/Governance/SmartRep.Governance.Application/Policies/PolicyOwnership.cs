using SmartRep.Application.Abstractions.Security;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.Governance.Application.Policies;

/// <summary>
/// من يضبط سياسات كل فئة (القرار D2.2، BR-03): التقنية بـ <see cref="Permissions.Governance.PoliciesTechnical"/>، والتجارية بـ
/// <see cref="Permissions.Governance.PoliciesBusiness"/>. يُطبَّق في القراءة (يرى كلٌّ فئاته) وفي التعديل (403 لفئة غيره).
/// </summary>
public static class PolicyOwnership
{
    /// <summary>صلاحية ضبط الفئة، ولا شيء لفئة بلا جهة (فلا يعدّلها أحد).</summary>
    public static string? PermissionFor(string category) =>
        PolicyCategories.Technical.Contains(category) ? Permissions.Governance.PoliciesTechnical
        : PolicyCategories.Business.Contains(category) ? Permissions.Governance.PoliciesBusiness
        : null;

    public static bool CanManage(Func<string, bool> has, string category) => PermissionFor(category) is { } permission && has(permission);

    /// <summary>الفئات التي يضبطها من يملك هذه الصلاحيات.</summary>
    public static IReadOnlyList<string> CategoriesOf(Func<string, bool> has) =>
        [.. PolicyCategories.Technical.Concat(PolicyCategories.Business).Where(category => CanManage(has, category))];
}
