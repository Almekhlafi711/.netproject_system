namespace SmartRep.CompanySimulator.Systems;

/// <summary>
/// مجالات نظام الـ ERP الخمسة بعقد التكامل v1 (ADR-0004، ADR-0007)، كل مجال تحت مساره: <c>/{system}/v1</c>. نظام ERP واحد
/// يخدمها كلها، و<c>hr</c> اختياري. تُضاف موارد كل مجال مع الوحدة التي تحتاجها في مرورنا على الوحدات (docs/plan)، فلا
/// يوجد مورد هنا لا يستخدمه أحد. ومسارات <c>/simulator</c> تحاكي ما يفعله موظفو الشركة في الـ ERP (للعرض والاختبار).
/// </summary>
public static class CompanySystemsMap
{
    public static readonly string[] Systems = ["hr", "accounting", "inventory", "crm", "sales"];

    /// <summary>مسارات محاكاة تعديلات موظفي الشركة في الـ ERP (محمية بمفتاح الـ API نفسه).</summary>
    public const string ControlPrefix = "/simulator";

    public static void Map(WebApplication app)
    {
        var groups = new Dictionary<string, RouteGroupBuilder>(StringComparer.Ordinal);
        foreach (var system in Systems)
        {
            var group = app.MapGroup($"/{system}/v1").WithTags(system).ProducesProblem(StatusCodes.Status401Unauthorized);
            group.MapGet("ping", () => TypedResults.Ok(new PingResponse(system, "ok", DateTime.UtcNow)))
                .WithName($"Ping_{system}")
                .WithSummary("فحص الاتصال");
            groups[system] = group;
        }

        var control = app.MapGroup(ControlPrefix).WithTags("simulator");
        Accounting.AccountingArea.Map(groups["accounting"], control);
        Inventory.InventoryArea.Map(groups["inventory"], control);
        Sales.SalesArea.Map(groups["sales"], control);
        Crm.CrmArea.Map(groups["crm"], control);
    }
}

/// <summary>رد فحص الاتصال.</summary>
public sealed record PingResponse(string System, string Status, DateTime AtUtc);
