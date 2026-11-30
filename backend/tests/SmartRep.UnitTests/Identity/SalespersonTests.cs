using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Salespersons;

namespace SmartRep.UnitTests.Identity;

/// <summary>مندوب المبيعات نسخة قراءة من الـ ERP، وربطه بحساب واحد لواحد (ADR-0007، قرارات الوحدة 2).</summary>
public sealed class SalespersonTests
{
    private const string Sales = "sales";
    private static readonly DateTime T0 = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Sanaa = Guid.NewGuid();
    private static readonly Guid Aden = Guid.NewGuid();

    private static Salesperson New(bool active = true) =>
        Salesperson.FromSource(Company, "101", Sales, " S-01 ", " أحمد الشامي ", null, Sanaa, active, T0, T0).Value;

    [Fact]
    public void FromSource_IsLinkedToTheErpRecord_AndUnassigned()
    {
        var salesperson = New();

        (salesperson.Code, salesperson.Name, salesperson.BranchId, salesperson.ExternalId).ShouldBe(("S-01", "أحمد الشامي", Sanaa, "101"));
        salesperson.UserId.ShouldBeNull();
        salesperson.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void BranchMoveAndDeactivation_AreReported_ForTheAccountToFollow()
    {
        var salesperson = New();

        var moved = salesperson.ApplyFromSource("101", Sales, "S-01", "أحمد الشامي", null, Aden, true, T0.AddMinutes(1), T0.AddMinutes(1)).Value;
        (moved.Applied, moved.MovedFromBranchId, moved.Deactivated).ShouldBe((true, (Guid?)Sanaa, false));
        salesperson.BranchId.ShouldBe(Aden);

        var stopped = salesperson.ApplyFromSource("101", Sales, "S-01", "أحمد الشامي", null, Aden, false, T0.AddMinutes(2), T0.AddMinutes(2)).Value;
        (stopped.Deactivated, stopped.BranchMoved).ShouldBe((true, false));

        var back = salesperson.ApplyFromSource("101", Sales, "S-01", "أحمد الشامي", null, Aden, true, T0.AddMinutes(3), T0.AddMinutes(3)).Value;
        back.Reactivated.ShouldBeTrue();
    }

    [Fact]
    public void OlderVersion_IsIgnored_AndAnotherErpRecordCannotTakeOver()
    {
        var salesperson = New();

        salesperson.ApplyFromSource("101", Sales, "S-01", "اسم قديم", null, Aden, true, T0.AddMinutes(-1), T0).Value.ShouldBe(SalespersonChange.None);
        (salesperson.Name, salesperson.BranchId).ShouldBe(("أحمد الشامي", Sanaa));

        salesperson.ApplyFromSource("999", Sales, "S-01", "آخر", null, Sanaa, true, T0.AddMinutes(1), T0).Error.Code.ShouldBe("Identity.SalespersonLinkedElsewhere");
    }

    [Fact]
    public void OneAccountPerSalesperson_AndOnlyWhileActive_D1()
    {
        var salesperson = New();
        var account = Guid.NewGuid();

        salesperson.LinkTo(account).IsSuccess.ShouldBeTrue();
        salesperson.LinkTo(account).IsSuccess.ShouldBeTrue();
        salesperson.LinkTo(Guid.NewGuid()).Error.Code.ShouldBe("Identity.SalespersonAlreadyLinked");

        salesperson.Unlink();
        salesperson.UserId.ShouldBeNull();

        New(active: false).LinkTo(account).Error.Code.ShouldBe("Identity.SalespersonInactive");
    }

    [Fact]
    public void AccountEffects_RaiseTheirAlerts()
    {
        var salesperson = New();
        var account = Guid.NewGuid();
        var team = Guid.NewGuid();

        salesperson.RecordAccountDisabled(account, team);
        salesperson.RecordAccountMoved(account, Aden);

        var disabled = salesperson.DomainEvents.OfType<SalespersonDeactivatedEvent>().ShouldHaveSingleItem();
        (disabled.UserId, disabled.TeamId, disabled.BranchId).ShouldBe((account, (Guid?)team, Sanaa));
        var moved = salesperson.DomainEvents.OfType<RepBranchMovedEvent>().ShouldHaveSingleItem();
        (moved.FromBranchId, moved.ToBranchId).ShouldBe((Aden, Sanaa));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("S-0123456789012345678901234567890")]
    public void InvalidCode_IsRejected(string code) =>
        Salesperson.FromSource(Company, "1", Sales, code, "اسم", null, Sanaa, true, T0, T0).Error.Code.ShouldBe("Identity.InvalidSalespersonCode");

    [Fact]
    public void ErrorsAreStable() => IdentityErrors.RepBranchFollowsErp.Code.ShouldBe("Identity.RepBranchFollowsErp");
}
