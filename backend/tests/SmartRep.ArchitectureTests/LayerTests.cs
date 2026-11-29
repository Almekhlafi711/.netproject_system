using System.Reflection;
using NetArchTest.Rules;
using SmartRep.Application.Abstractions.Messaging;

namespace SmartRep.ArchitectureTests;

/// <summary>
/// قواعد Clean Architecture داخل كل وحدة:
///  Domain   ← لا يعتمد على شيء (سوى SharedKernel).
///  Application ← يعتمد على Domain فقط، ولا يعرف Infrastructure ولا Presentation.
///  Presentation ← لا يعرف Infrastructure.
/// </summary>
public sealed class LayerTests
{
    /// <summary>الوحدات المبنية فعلياً. أضف اسم كل وحدة هنا عند بدء العمل عليها.</summary>
    public static TheoryData<string> Modules => new() { "Organization", "Governance", "Identity", "Notifications", "Catalog", "Customers", "Planning", "Field", "Inventory", "Sales", "Distribution", "Profitability" };

    [Theory]
    [MemberData(nameof(Modules))]
    public void Domain_ShouldNotDependOn_OtherLayersOrFrameworks(string module)
    {
        var result = Types.InAssembly(Load($"SmartRep.{module}.Domain"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"SmartRep.{module}.Application",
                $"SmartRep.{module}.Infrastructure",
                $"SmartRep.{module}.Presentation",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore.Http",
                "Microsoft.AspNetCore.Builder")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Application_ShouldNotDependOn_InfrastructureOrPresentation(string module)
    {
        var result = Types.InAssembly(Load($"SmartRep.{module}.Application"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"SmartRep.{module}.Infrastructure",
                $"SmartRep.{module}.Presentation",
                "SmartRep.Infrastructure.Common",
                "Microsoft.EntityFrameworkCore.SqlServer")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Presentation_ShouldNotDependOn_Infrastructure(string module)
    {
        var result = Types.InAssembly(Load($"SmartRep.{module}.Presentation"))
            .ShouldNot()
            .HaveDependencyOn($"SmartRep.{module}.Infrastructure")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Handlers_ShouldBeInternalAndSealed(string module)
    {
        // المعالجات تفصيل داخلي للوحدة: لا يستدعيها أحد مباشرة، بل عبر الواجهة المسجلة في DI
        var result = Types.InAssembly(Load($"SmartRep.{module}.Application"))
            .That()
            .ImplementInterface(typeof(ICommandHandler<,>))
            .Or().ImplementInterface(typeof(ICommandHandler<>))
            .Or().ImplementInterface(typeof(IQueryHandler<,>))
            .Should()
            .NotBePublic()
            .And().BeSealed()
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    internal static Assembly Load(string name) => Assembly.Load(name);

    internal static string Describe(NetArchTest.Rules.TestResult result) =>
        "الأنواع المخالفة: " + string.Join(", ", result.FailingTypeNames ?? []);
}
