using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Users;
using SmartRep.Identity.Domain;

namespace SmartRep.UnitTests.Identity;

/// <summary>فصل المهام: BR-03 و FR-35.</summary>
public sealed class AccessPolicyGuardTests
{
    [Fact]
    public void AdminWithCommercialRole_IsRejected_BR03()
    {
        var result = AccessPolicyGuard.Validate([Roles.SystemAdmin, Roles.SalesRep], []);

        result.Error.ShouldBe(IdentityErrors.CommercialPermissionForAdmin);
    }

    [Fact]
    public void AdminWithCommercialPermission_IsRejected_BR03()
    {
        var result = AccessPolicyGuard.Validate([Roles.ItAdmin], [Permissions.Sales.InvoiceCreate]);

        result.Error.ShouldBe(IdentityErrors.CommercialPermissionForAdmin);
    }

    [Fact]
    public void ConflictingPermissions_AreRejected_FR35()
    {
        var result = AccessPolicyGuard.Validate(
            [Roles.SalesRep],
            [Permissions.Inventory.CountPerform, Permissions.Inventory.AdjustmentApprove]);

        result.Error.Code.ShouldBe("FR-35.ConflictingPermissions");
    }

    [Fact]
    public void DefaultRolePermissions_AllPassTheGuard()
    {
        // ضمانة أن الصلاحيات الافتراضية في الزرع الأولي لا تخالف قواعد فصل المهام نفسها
        foreach (var (role, permissions) in Permissions.DefaultRolePermissions)
        {
            AccessPolicyGuard.Validate([role], permissions).IsSuccess
                .ShouldBeTrue($"صلاحيات الدور {role} الافتراضية تخالف فصل المهام");
        }
    }

    [Theory]
    [InlineData(ScopeLevel.Branch, false, false, false, false)]
    [InlineData(ScopeLevel.Branch, true, false, false, true)]
    [InlineData(ScopeLevel.Own, true, false, false, false)]
    [InlineData(ScopeLevel.Own, true, true, false, true)]
    [InlineData(ScopeLevel.Company, false, false, false, true)]
    public void ValidateScope_RequiresMatchingUnits(ScopeLevel level, bool branch, bool team, bool warehouse, bool expected)
    {
        var result = AccessPolicyGuard.ValidateScope(
            level,
            branch ? Guid.NewGuid() : null,
            team ? Guid.NewGuid() : null,
            warehouse ? Guid.NewGuid() : null);

        result.IsSuccess.ShouldBe(expected);
    }
}
