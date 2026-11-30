using System.Reflection;
using NetArchTest.Rules;
using SmartRep.Api.Extensions;

namespace SmartRep.ArchitectureTests;

/// <summary>
/// فصل بيانات العرض عن مسار التشغيل (المرحلة 0.5، docs/demo-data):
///  - الخادم لا يزرع بيانات عرض: لا ينفّذ زارع عرض، ولا يستخدم أي نوع عرض من الوحدات.
///  - زرع العرض داخل الوحدات قائمة تتقلص فقط: كل جديد يُكتب في أداة SmartRep.DemoData، وما يُنقل منها يُحذف من القائمة.
/// </summary>
public sealed class DemoDataBoundaryTests
{
    private static readonly string[] ModuleNames =
        ["Organization", "Governance", "Identity", "Notifications", "Catalog", "Customers", "Planning", "Field", "Inventory", "Sales", "Distribution", "Profitability", "Integration"];

    /// <summary>
    /// ما بقي من زرع العرض داخل الوحدات، ويُنقل كلٌّ منه عند المرور بوحدته: البيانات الأساسية إلى المحاكي عبر المزامنة،
    /// والتاريخ التجريبي إلى الأداة. القائمة لا تُزاد.
    /// </summary>
    private static readonly HashSet<string> RemainingModuleDemoSeeders =
    [
        "SmartRep.Organization.Infrastructure.OrganizationSeeder.SeedDemoStructureAsync",
        "SmartRep.Organization.Infrastructure.OrganizationSeeder.AssignDemoSupervisorAsync",
        "SmartRep.Catalog.Infrastructure.CatalogSeeder.SeedDemoAsync",
        "SmartRep.Customers.Infrastructure.CustomersSeeder.SeedDemoAsync",
        "SmartRep.Planning.Infrastructure.PlanningSeeder.SeedDemoAsync",
        "SmartRep.Inventory.Infrastructure.InventorySeeder.SeedDemoAsync",
        "SmartRep.Sales.Infrastructure.SalesSeeder.SeedDemoAsync",
        "SmartRep.Distribution.Infrastructure.DistributionSeeder.SeedDemoAsync",
    ];

    /// <summary>
    /// استثناء موثق واحد في الخادم: محاكاة حركة المناديب لخريطة الفريق الحية (بيئة التطوير وبإعداد صريح فقط). يلزمها
    /// خادم SignalR نفسه، فتُنقل في وحدة الميدان إلى محاكٍ يتصل بالـ API كجهاز مندوب.
    /// </summary>
    private const string FieldSimulatorException = "DemoFieldSimulator";

    private static IEnumerable<Assembly> ModuleInfrastructure() =>
        ModuleNames.Select(m => LayerTests.Load($"SmartRep.{m}.Infrastructure"));

    [Fact]
    public void Host_DoesNotImplementADemoSeeder()
    {
        var seeders = Types.InAssembly(typeof(CompositionExtensions).Assembly)
            .That().ImplementInterface(typeof(IDevelopmentDataSeeder))
            .GetTypes()
            .Select(t => t.FullName)
            .ToList();

        seeders.ShouldBeEmpty("الخادم لا يحمل زارع عرض؛ مكانه أداة SmartRep.DemoData");
    }

    [Fact]
    public void Host_DoesNotUseModuleDemoTypes()
    {
        var demoTypes = ModuleInfrastructure()
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Name.StartsWith("Demo", StringComparison.Ordinal))
            .Select(t => t.FullName!)
            .ToArray();
        demoTypes.ShouldNotBeEmpty();

        var result = Types.InAssembly(typeof(CompositionExtensions).Assembly)
            .That().DoNotHaveName(FieldSimulatorException)
            .ShouldNot().HaveDependencyOnAny(demoTypes)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue("الخادم يستخدم أنواع عرض من الوحدات؛ انقل الزرع إلى SmartRep.DemoData. " + LayerTests.Describe(result));

        // عيّنة ضابطة: القاعدة نفسها تكشف الأداة التي تستخدم هذه الأنواع فعلاً، فنجاحها على الخادم ليس فراغاً
        Types.InAssembly(typeof(SmartRep.DemoData.DemoCompanySeeder).Assembly)
            .ShouldNot().HaveDependencyOnAny(demoTypes)
            .GetResult().IsSuccessful.ShouldBeFalse();
    }

    [Fact]
    public void ModuleDemoSeeding_OnlyShrinks()
    {
        var current = ModuleInfrastructure()
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.Name.Contains("Demo", StringComparison.Ordinal))
                .Select(m => $"{t.FullName}.{m.Name}"))
            .ToHashSet(StringComparer.Ordinal);

        var added = current.Except(RemainingModuleDemoSeeders).Order(StringComparer.Ordinal).ToList();
        added.ShouldBeEmpty("زرع عرض جديد داخل وحدة؛ اكتبه في أداة SmartRep.DemoData لا في مسار التشغيل");

        var moved = RemainingModuleDemoSeeders.Except(current).Order(StringComparer.Ordinal).ToList();
        moved.ShouldBeEmpty("نُقل زرع عرض من وحدته؛ احذفه من RemainingModuleDemoSeeders لتبقى القائمة مطابقة");
    }
}
