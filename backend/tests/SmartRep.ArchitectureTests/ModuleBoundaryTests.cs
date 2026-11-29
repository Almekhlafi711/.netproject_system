using NetArchTest.Rules;

namespace SmartRep.ArchitectureTests;

/// <summary>
/// قاعدة Modular Monolith الأهم: لا تعتمد وحدة على تفاصيل وحدة أخرى.
/// التواصل بين الوحدات يكون عبر أحداث (Outbox) أو عقود صريحة فقط،
/// وبذلك يمكن فصل أي وحدة لاحقاً إلى خدمة مستقلة (Microservice) دون إعادة كتابتها.
/// </summary>
public sealed class ModuleBoundaryTests
{
    private static readonly string[] AllModules =
    [
        "Organization", "Governance", "Identity", "Catalog", "Customers", "Planning",
        "Field", "Inventory", "Sales", "Distribution", "Profitability", "Notifications", "Integration",
    ];

    [Theory]
    [MemberData(nameof(LayerTests.Modules), MemberType = typeof(LayerTests))]
    public void Module_ShouldNotDependOn_OtherModules(string module)
    {
        var others = AllModules.Where(m => m != module).Select(m => $"SmartRep.{m}.").ToArray();

        foreach (var layer in new[] { "Domain", "Application", "Infrastructure", "Presentation" })
        {
            var result = Types.InAssembly(LayerTests.Load($"SmartRep.{module}.{layer}"))
                .ShouldNot()
                .HaveDependencyOnAny(others)
                .GetResult();

            result.IsSuccessful.ShouldBeTrue($"{module}.{layer} → {LayerTests.Describe(result)}");
        }
    }
}
