using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Policies;
using SmartRep.SharedKernel.Policies;

namespace SmartRep.UnitTests.Governance;

/// <summary>
/// F2.7 (القرار D2.2، BR-03): لكل سياسة معرّفة جهة واحدة تضبطها؛ التجارية صلاحية تجارية فلا تُمنح لمسؤول ولو إضافياً،
/// والتقنية ليست تجارية. وفئة بلا جهة لا يعدّلها أحد ولو ملك الصلاحيتين.
/// </summary>
public sealed class PolicyOwnershipRulesTests
{
    private static readonly Func<string, bool> Everything = _ => true;

    [Fact]
    public void EveryDefinedPolicy_HasExactlyOneOwner()
    {
        foreach (var definition in PolicyKeys.Defaults)
        {
            (PolicyCategories.Technical.Contains(definition.Category) ^ PolicyCategories.Business.Contains(definition.Category))
                .ShouldBeTrue($"فئة السياسة {definition.Key} («{definition.Category}») بلا جهة واحدة تضبطها");
        }
    }

    [Theory]
    [InlineData(PolicyCategories.Security, Permissions.Governance.PoliciesTechnical)]
    [InlineData(PolicyCategories.Tracking, Permissions.Governance.PoliciesTechnical)]
    [InlineData(PolicyCategories.Forecast, Permissions.Governance.PoliciesTechnical)]
    [InlineData(PolicyCategories.Approval, Permissions.Governance.PoliciesBusiness)]
    [InlineData(PolicyCategories.Field, Permissions.Governance.PoliciesBusiness)]
    [InlineData(PolicyCategories.Planning, Permissions.Governance.PoliciesBusiness)]
    [InlineData(PolicyCategories.Sales, Permissions.Governance.PoliciesBusiness)]
    public void Category_IsManagedByItsPermissionOnly(string category, string permission)
    {
        PolicyOwnership.PermissionFor(category).ShouldBe(permission);
        PolicyOwnership.CanManage(p => p == permission, category).ShouldBeTrue();
        PolicyOwnership.CanManage(p => p != permission, category).ShouldBeFalse();
    }

    [Fact]
    public void UnownedCategory_IsManagedByNoOne()
    {
        PolicyOwnership.PermissionFor("billing").ShouldBeNull();
        PolicyOwnership.CanManage(Everything, "billing").ShouldBeFalse();
        PolicyOwnership.CategoriesOf(Everything).ShouldNotContain("billing");
    }

    [Fact]
    public void BusinessPolicies_AreCommercial_TechnicalOnesAreNot()
    {
        Permissions.IsCommercial(Permissions.Governance.PoliciesBusiness).ShouldBeTrue();
        Permissions.IsCommercial(Permissions.Governance.PoliciesTechnical).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Roles.GeneralManager, true, false)]
    [InlineData(Roles.SystemAdmin, false, true)]
    [InlineData(Roles.ItAdmin, false, true)]
    [InlineData(Roles.SalesManager, false, false)]
    [InlineData(Roles.FinanceManager, false, false)]
    public void Role_ManagesItsSideOnly(string role, bool business, bool technical)
    {
        var granted = Permissions.DefaultRolePermissions[role];

        granted.Contains(Permissions.Governance.PoliciesBusiness).ShouldBe(business);
        granted.Contains(Permissions.Governance.PoliciesTechnical).ShouldBe(technical);
    }
}
