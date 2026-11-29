namespace SmartRep.CompanySimulator.Systems;

/// <summary>
/// أنظمة الشركة الخمسة بعقد التكامل v1 (ADR-0004)، كل نظام تحت مساره: <c>/{system}/v1</c>.
/// تبدأ بفحص الاتصال فقط، وتُضاف موارد كل نظام (الفروع، الموظفون، الأصناف، العملاء...) مع الوحدة التي تحتاجها في
/// مرورنا على الوحدات (docs/plan)، فلا يوجد مورد هنا لا يستخدمه أحد.
/// </summary>
public static class CompanySystemsMap
{
    public static readonly string[] Systems = ["hr", "accounting", "inventory", "crm", "sales"];

    public static void Map(WebApplication app)
    {
        foreach (var system in Systems)
        {
            var group = app.MapGroup($"/{system}/v1").WithTags(system);
            group.MapGet("ping", () => Results.Ok(new { system, status = "ok", atUtc = DateTime.UtcNow }))
                .WithSummary("فحص الاتصال");
        }
    }
}
