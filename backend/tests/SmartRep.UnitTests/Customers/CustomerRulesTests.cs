using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Customers.Domain.Prospects;

namespace SmartRep.UnitTests.Customers;

/// <summary>قواعد العمل الخاصة بالعملاء والأسعار على مستوى النطاق (بلا قاعدة بيانات).</summary>
public sealed class CustomerRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 9, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    private static readonly RepInfo RepA = new(Guid.NewGuid(), "أحمد", Guid.NewGuid());
    private static readonly RepInfo RepB = new(Guid.NewGuid(), "سالم", Guid.NewGuid());

    private static Customer NewCustomer() => Customer.Create(
        Guid.NewGuid(), Guid.NewGuid(), "C-00001",
        new CustomerProfile("بقالة", null, CustomerSegment.Retail, null, null, null, null, null, null, null, null, null, null, null),
        100_000, 7, null);

    [Fact]
    public void Transfer_ClosesPreviousPeriod_DayBeforeNewOne()
    {
        var customer = NewCustomer();
        customer.AssignTo(RepA, Today.AddDays(-60), Now.AddDays(-60), null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م").IsSuccess.ShouldBeTrue();

        var result = customer.AssignTo(RepB, Today, Now, "تحويل", DebtResponsibility.NewRep, Guid.NewGuid(), "م");

        result.IsSuccess.ShouldBeTrue();
        customer.CurrentRepId.ShouldBe(RepB.UserId);
        customer.CurrentTeamId.ShouldBe(RepB.TeamId);
        var previous = customer.Assignments.Single(a => a.RepId == RepA.UserId);
        previous.ValidTo.ShouldBe(Today.AddDays(-1));
        var current = customer.Assignments.Single(a => a.ValidTo is null);
        current.DebtResponsibility.ShouldBe(DebtResponsibility.NewRep);
        current.PreviousRepName.ShouldBe("أحمد");
    }

    [Fact]
    public void Transfer_StartingBeforeCurrentPeriod_IsRejected_BR04()
    {
        var customer = NewCustomer();
        customer.AssignTo(RepA, Today.AddDays(-10), Now, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م");

        var result = customer.AssignTo(RepB, Today.AddDays(-20), Now, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م");

        result.Error.Code.ShouldBe("BR-04.Overlap");
        customer.Assignments.Count.ShouldBe(1);
    }

    [Fact]
    public void Transfer_ToSameRep_OrFutureDate_IsRejected()
    {
        var customer = NewCustomer();
        customer.AssignTo(RepA, Today.AddDays(-10), Now, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م");

        customer.AssignTo(RepA, Today, Now, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م").Error.Code.ShouldBe("BR-04.AlreadyAssigned");
        customer.AssignTo(RepB, Today.AddDays(5), Now, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م").IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Suspend_RequiresReason_AndNeverDeletes()
    {
        var customer = NewCustomer();

        customer.Suspend(" ").IsFailure.ShouldBeTrue();
        customer.Suspend("شيك مرتجع").IsSuccess.ShouldBeTrue();
        customer.Status.ShouldBe(CustomerStatus.Suspended);
        customer.IsDeleted.ShouldBeFalse();
        customer.Reactivate().IsSuccess.ShouldBeTrue();
        customer.StatusReason.ShouldBeNull();
    }

    [Fact]
    public void Prospect_CannotBeReviewedBySubmitter_BR02()
    {
        var prospect = TargetCustomer.Submit(Guid.NewGuid(), Guid.NewGuid(), null, "مستهدف", CustomerSegment.Retail,
            null, null, null, null, null, null, null, null, RepA, Now);

        prospect.Approve(RepA.UserId, "أحمد", Guid.NewGuid(), null, Now).Error.Code.ShouldBe("BR-02.SelfReview");
        prospect.Reject(Guid.NewGuid(), "مشرف", "", Now).IsFailure.ShouldBeTrue();
        prospect.Reject(Guid.NewGuid(), "مشرف", "خارج المنطقة", Now).IsSuccess.ShouldBeTrue();
        prospect.Status.ShouldBe(ProspectStatus.Rejected);
    }

    [Fact]
    public void PriceList_MinPriceAbovePrice_IsRejected_BR05()
    {
        var list = PriceList.Create(Guid.NewGuid(), "WHL", "جملة", "YER", Today, null).Value;
        var product = Guid.NewGuid();

        list.SetPrices([new PriceInput(product, 1000, 1100)]).Error.Code.ShouldBe("BR-05.InvalidMinPrice");
        list.SetPrices([new PriceInput(product, 1000, 950)]).IsSuccess.ShouldBeTrue();

        // التحديث يعدّل السطر نفسه ولا ينشئ سطراً جديداً
        var lineId = list.Lines.Single().Id;
        list.SetPrices([new PriceInput(product, 1050, 980)]).IsSuccess.ShouldBeTrue();
        list.Lines.Single().Id.ShouldBe(lineId);
        list.Lines.Single().Price.ShouldBe(1050);
    }

    [Fact]
    public void PartnerTiers_MustBeDistinctAndReasonable()
    {
        var terms = new PartnerTerms("موزع", PartnerKind.Distributor, null, null, null, null, null, 10, 30, 1_000_000, Today, null, null);

        Partner.Create(Guid.NewGuid(), Guid.NewGuid(), "D-0001", terms, [new(100, 1), new(100, 2)]).IsFailure.ShouldBeTrue();
        Partner.Create(Guid.NewGuid(), Guid.NewGuid(), "D-0001", terms, [new(100, 45)]).IsFailure.ShouldBeTrue();

        var partner = Partner.Create(Guid.NewGuid(), Guid.NewGuid(), "D-0001", terms, [new(500, 2), new(100, 1)]).Value;
        partner.Tiers.Select(t => t.MinQuantity).ShouldBe([100m, 500m]);
    }
}
