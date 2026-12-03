using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Users;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Access;

namespace SmartRep.UnitTests.Identity;

/// <summary>الصلاحيات الإضافية (ADR-0006): دورة حياة المنح، والقيود الأربعة، وثبات فهرس الصلاحيات.</summary>
public sealed class PermissionGrantTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Grantor = Guid.NewGuid();
    private static readonly Guid Grantee = Guid.NewGuid();

    private static PermissionGrant Issue(DateTime? expiresAtUtc = null) =>
        PermissionGrant.Issue(Guid.NewGuid(), Grantee, Permissions.Planning.Read, "تغطية إجازة", expiresAtUtc, Grantor, "المدير العام", Now).Value;

    // ---------- دورة حياة المنح ----------

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("قصير")]
    public void Issue_RequiresAReason(string reason) =>
        PermissionGrant.Issue(Guid.NewGuid(), Grantee, Permissions.Planning.Read, reason, null, Grantor, "م", Now)
            .Error.ShouldBe(IdentityErrors.GrantReasonRequired);

    [Fact]
    public void Issue_RejectsAnExpiryThatIsNotInTheFuture() =>
        PermissionGrant.Issue(Guid.NewGuid(), Grantee, Permissions.Planning.Read, "سبب كافٍ", Now, Grantor, "م", Now)
            .Error.ShouldBe(IdentityErrors.GrantExpiryInPast);

    [Fact]
    public void Grant_IsEffectiveUntilItsExpiry_ThenExpiresExactlyAtIt()
    {
        var expiry = Now.AddDays(7);
        var grant = Issue(expiry);

        grant.IsEffective(expiry.AddTicks(-1)).ShouldBeTrue();
        grant.IsEffective(expiry).ShouldBeFalse();
        grant.StatusAt(expiry).ShouldBe(PermissionGrantStatus.Expired);
        grant.Status.ShouldBe(PermissionGrantStatus.Active);

        grant.Expire(expiry.AddTicks(-1)).ShouldBeFalse();
        grant.Expire(expiry.AddHours(1)).ShouldBeTrue();
        (grant.Status, grant.EndedAtUtc).ShouldBe((PermissionGrantStatus.Expired, expiry));
        grant.Expire(expiry.AddHours(2)).ShouldBeFalse();
    }

    [Fact]
    public void GrantWithoutExpiry_StaysEffectiveUntilRevoked()
    {
        var grant = Issue();
        grant.IsEffective(Now.AddYears(5)).ShouldBeTrue();
        grant.Expire(Now.AddYears(5)).ShouldBeFalse();

        grant.Revoke(Grantor, "مسؤول النظام", "انتهت الحاجة", Now.AddDays(1)).IsSuccess.ShouldBeTrue();
        (grant.Status, grant.EndedAtUtc, grant.RevokeReason).ShouldBe((PermissionGrantStatus.Revoked, Now.AddDays(1), "انتهت الحاجة"));
        grant.IsEffective(Now.AddDays(1)).ShouldBeFalse();
    }

    [Fact]
    public void Revoke_RequiresAReason_AndOnlyAnEffectiveGrant()
    {
        var grant = Issue(Now.AddDays(1));
        grant.Revoke(Grantor, "م", " ", Now).Error.ShouldBe(IdentityErrors.RevokeReasonRequired);
        grant.Status.ShouldBe(PermissionGrantStatus.Active);

        // المنتهية مدتها لا تُسحب (انتهت أصلاً)، والمسحوبة لا تُسحب مرتين
        grant.Revoke(Grantor, "م", "سحب متأخر", Now.AddDays(2)).Error.ShouldBe(IdentityErrors.GrantNotActive);
        var other = Issue();
        other.Revoke(Grantor, "م", "سحب أول", Now).IsSuccess.ShouldBeTrue();
        other.Revoke(Grantor, "م", "سحب ثانٍ", Now).Error.ShouldBe(IdentityErrors.GrantNotActive);
    }

    // ---------- القيود الأربعة ----------

    private static readonly IReadOnlyList<string> FinanceBasic = Permissions.DefaultRolePermissions[Roles.FinanceManager];

    private static SmartRep.SharedKernel.Results.Result Validate(
        string permission, string role = Roles.FinanceManager, Guid? grantor = null, IReadOnlyCollection<string>? active = null) =>
        AccessPolicyGuard.ValidateGrant(
            grantor ?? Grantor, Grantee, [role], Permissions.DefaultRolePermissions[role], active ?? [], permission);

    [Fact]
    public void ValidGrant_Passes() => Validate(Permissions.Planning.Read).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Rule1_NobodyGrantsThemselves() =>
        Validate(Permissions.Planning.Read, grantor: Grantee).Error.ShouldBe(IdentityErrors.SelfGrant);

    [Fact]
    public void Rule2_AccessControlPermissionsAreNotGrantable()
    {
        Permissions.NonGrantable.ShouldContain(Permissions.Identity.PermissionsGrant);
        Permissions.NonGrantable.ShouldContain(Permissions.Identity.UsersManage);
        foreach (var permission in Permissions.NonGrantable)
        {
            Validate(permission).Error.Code.ShouldBe("Identity.NotGrantable");
            Validate(permission, Roles.SystemAdmin).Error.Code.ShouldBe("Identity.NotGrantable");
        }
    }

    [Theory]
    [InlineData(Roles.SystemAdmin)]
    [InlineData(Roles.ItAdmin)]
    public void Rule3_NoCommercialPermissionForAdminRoles_BR03(string role)
    {
        Validate(Permissions.Sales.Read, role).Error.ShouldBe(IdentityErrors.CommercialGrantForAdmin);

        // صلاحية غير تجارية تجوز لهما (مثل سجل التدقيق لمسؤول التقنية)
        Validate(Permissions.Governance.AuditRead, Roles.ItAdmin).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Rule4_NoConflictingPair_WithBasicOrActiveGrants_FR35()
    {
        // مع الأساسية: المندوب يصدر الفواتير فلا يعتمد
        Validate(Permissions.Governance.ApprovalsDecide, Roles.SalesRep).Error.Code.ShouldBe("FR-35.ConflictingPermissions");

        // مع إضافية سارية: من مُنح الجرد لا يُمنح اعتماد تسويته
        Validate(Permissions.Inventory.AdjustmentApprove, Roles.WarehouseKeeper, active: [Permissions.Inventory.CountPerform])
            .Error.Code.ShouldBe("FR-35.ConflictingPermissions");
    }

    /// <summary>
    /// الزوجان المضافان في مراجعة F1.11 (BR-02)، والرفض يسمّي الزوج نفسه: لا زوج آخر يرفض هذه المنح.
    /// </summary>
    [Theory]
    [InlineData(Roles.SalesRep, Permissions.Field.CustodyManage, Permissions.Field.CustodyRequest)]        // حامل العهدة لا يسوّيها
    [InlineData(Roles.FieldSupervisor, Permissions.Field.CustodyManage, Permissions.Field.CustodyRequest)]
    [InlineData(Roles.WarehouseKeeper, Permissions.Field.CustodyRequest, Permissions.Field.CustodyManage)] // ومن يسوّي العهد لا يحملها
    [InlineData(Roles.SalesRep, Permissions.Sales.CreditNoteIssue, Permissions.Sales.InvoiceCreate)]      // البائع لا يلغي أثر بيعه
    public void Rule4_CustodyAndCreditNotePairs_F1_11(string role, string permission, string conflictsWithBasic)
    {
        Permissions.DefaultRolePermissions[role].ShouldContain(conflictsWithBasic);

        var error = Validate(permission, role).Error;
        error.Code.ShouldBe("FR-35.ConflictingPermissions");
        error.Message.ShouldContain($"«{conflictsWithBasic}»");
        error.Message.ShouldContain($"«{permission}»");
    }

    [Fact]
    public void GrantInRoleAlready_OrActiveAlready_OrUnknown_IsRejected()
    {
        Validate(FinanceBasic[0]).Error.Code.ShouldBe("Identity.AlreadyInRole");
        Validate(Permissions.Planning.Read, active: [Permissions.Planning.Read]).Error.Code.ShouldBe("Identity.AlreadyGranted");
        Validate("made.up.permission").Error.Code.ShouldBe("Identity.UnknownPermission");
    }

    // ---------- ثبات الفهرس ----------

    [Fact]
    public void OnlySystemAdminAndGeneralManager_HoldTheGrantPower()
    {
        Permissions.DefaultRolePermissions.Where(r => r.Value.Contains(Permissions.Identity.PermissionsGrant)).Select(r => r.Key)
            .Order(StringComparer.Ordinal).ShouldBe([Roles.GeneralManager, Roles.SystemAdmin]);

        // المانح يحتاج رؤية الموظفين وصلاحياتهم
        Permissions.DefaultRolePermissions[Roles.GeneralManager].ShouldContain(Permissions.Identity.UsersRead);
    }

    [Fact]
    public void Catalog_IsConsistent()
    {
        Permissions.All.Select(p => p.Code).ShouldBeUnique();
        Permissions.NonGrantable.ShouldAllBe(p => Permissions.IsKnown(p));
        Permissions.DefaultRolePermissions.Values.SelectMany(p => p).ShouldAllBe(p => Permissions.IsKnown(p));
        Permissions.ConflictingPairs.ShouldAllBe(p => Permissions.IsKnown(p.First) && Permissions.IsKnown(p.Second));
    }
}
