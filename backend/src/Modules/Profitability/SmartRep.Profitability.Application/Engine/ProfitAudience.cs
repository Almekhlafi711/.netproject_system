using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Profitability.Application.Engine;

/// <summary>
/// من يُشعَر بأرقام الربحية: الإنذار يحمل صافي الربح والمبيعات، فلا يصل إلا لمن يملك التكلفة كذلك (F3.13)، كما أن نقاط
/// الربحية كلها مغلقة دونها.
/// </summary>
internal static class ProfitAudience
{
    public static bool ReceivesProfitAlerts(this DirectoryUser user) =>
        user.Has(Permissions.Profitability.AlertsReceive) && user.Has(Permissions.Catalog.CostRead);
}
