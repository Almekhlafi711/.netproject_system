using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.UnitTests.Customers;

/// <summary>
/// العميل نسخة قراءة من مجال العملاء في الـ ERP (ADR-0009، F3.6): المزامنة تكتب ما يملكه الـ ERP وحده، ولا تمس الحقول المحلية
/// (D3.5) ولا الإسناد ولا إيقاف الآجل الميداني (D3.2).
/// </summary>
public sealed class CustomerReplicaRulesTests
{
    private const string Crm = "crm";
    private static readonly DateTime T0 = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(T0);
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid Hq = Guid.NewGuid();
    private static readonly Guid Territory = Guid.NewGuid();
    private static readonly RepInfo Rep = new(Guid.NewGuid(), "أحمد", Guid.NewGuid());

    private static CustomerSourceData Data(
        string code = " c-00001 ", string name = " بقالة الوفاء ", decimal credit = 250_000, int days = 7, Guid? branch = null, bool active = true) =>
        new(code, name, null, " 771234500 ", "صنعاء", " ", null, null, credit, days, PriceListId: null, branch ?? Hq, active);

    private static Customer NewCustomer() => Customer.FromSource(CompanyId, "5001", Crm, Data(), T0, T0, bulkLoad: false).Value;

    [Fact]
    public void FromSource_NormalizesAndLinks_AndOlderVersionsAreIgnored()
    {
        var customer = NewCustomer();

        (customer.Code, customer.Name, customer.Phone, customer.Address).ShouldBe(("C-00001", "بقالة الوفاء", "771234500", null));
        (customer.ExternalId, customer.SourceSystem, customer.SyncedAtUtc, customer.Status).ShouldBe(("5001", Crm, (DateTime?)T0, CustomerStatus.Active));

        customer.ApplyFromSource("5001", Crm, Data(credit: 900_000), T0.AddMinutes(-1), T0.AddHours(1)).Value.ShouldBe(SourceChange.Unchanged);
        customer.CreditLimit.ShouldBe(250_000);

        customer.ApplyFromSource("5001", Crm, Data(credit: 900_000), T0.AddMinutes(1), T0.AddHours(1)).Value.ShouldBe(SourceChange.Updated);
        customer.CreditLimit.ShouldBe(900_000);
    }

    [Fact]
    public void ErpChange_LeavesFieldProfileAssignmentAndCreditHold()
    {
        var customer = NewCustomer();
        customer.UpdateFieldProfile(new(CustomerSegment.Supermarket, Territory, "المدير", 15.39m, 44.20m, 120, "صباحاً")).IsSuccess.ShouldBeTrue();
        customer.AssignTo(Rep, Today, T0, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م").IsSuccess.ShouldBeTrue();
        customer.HoldCredit("شيك مرتجع", T0);

        customer.ApplyFromSource("5001", Crm, Data(name: "بقالة الوفاء الجديدة", credit: 750_000), T0.AddMinutes(1), T0).IsSuccess.ShouldBeTrue();

        (customer.Name, customer.CreditLimit).ShouldBe(("بقالة الوفاء الجديدة", 750_000m));
        (customer.Segment, customer.TerritoryId, customer.ContactPerson, customer.Latitude, customer.Longitude, customer.GeofenceMeters, customer.Notes)
            .ShouldBe((CustomerSegment.Supermarket, (Guid?)Territory, "المدير", (decimal?)15.39m, (decimal?)44.20m, (int?)120, "صباحاً"));
        (customer.CurrentRepId, customer.CreditHold, customer.CreditHoldReason).ShouldBe(((Guid?)Rep.UserId, true, "شيك مرتجع"));
    }

    [Fact]
    public void ErpStop_SuspendsWithReason_ReactivationClearsIt_AndNothingIsDeleted()
    {
        var customer = NewCustomer();

        customer.ApplyFromSource("5001", Crm, Data(active: false), T0.AddMinutes(1), T0).Value.ShouldBe(SourceChange.Deactivated);
        (customer.Status, customer.StatusReason, customer.IsDeleted).ShouldBe((CustomerStatus.Suspended, Customer.StoppedInErp, false));

        customer.ApplyFromSource("5001", Crm, Data(), T0.AddMinutes(2), T0).Value.ShouldBe(SourceChange.Reactivated);
        (customer.Status, customer.StatusReason).ShouldBe((CustomerStatus.Active, null));
    }

    [Fact]
    public void ErpBranchChange_ClearsTheTerritoryOfTheOldBranch_AndKeepsTheAssignment()
    {
        var customer = NewCustomer();
        customer.UpdateFieldProfile(new(CustomerSegment.Retail, Territory, null, 15.3m, 44.2m, null, null));
        customer.AssignTo(Rep, Today, T0, null, DebtResponsibility.PreviousRep, Guid.NewGuid(), "م");
        var aden = Guid.NewGuid();

        customer.ApplyFromSource("5001", Crm, Data(branch: aden), T0.AddMinutes(1), T0).IsSuccess.ShouldBeTrue();

        (customer.BranchId, customer.TerritoryId, customer.Latitude, customer.CurrentRepId).ShouldBe((aden, (Guid?)null, (decimal?)15.3m, (Guid?)Rep.UserId));
    }

    [Theory]
    [InlineData("C 00001", "بقالة", 1000, 7)]
    [InlineData("عميل-1", "بقالة", 1000, 7)]
    [InlineData("C-00001", " ", 1000, 7)]
    [InlineData("C-00001", "بقالة", -1, 7)]
    [InlineData("C-00001", "بقالة", 1000, 400)]
    public void InvalidSourceData_IsRejected(string code, string name, decimal credit, int days) =>
        Customer.FromSource(CompanyId, "5001", Crm, Data(code, name, credit, days), T0, T0, bulkLoad: false).IsFailure.ShouldBeTrue();

    [Fact]
    public void LinkedToAnotherErpRecord_IsNotOverwritten()
    {
        var customer = NewCustomer();

        customer.ApplyFromSource("5002", Crm, Data(), T0.AddMinutes(1), T0).Error.Code.ShouldBe("Customers.LinkedElsewhere");
    }

    [Fact]
    public void FieldProfile_NeedsBothCoordinatesOrNone()
    {
        var customer = NewCustomer();

        customer.UpdateFieldProfile(new(CustomerSegment.Retail, null, null, 15.3m, null, null, null)).Error.Code.ShouldBe("Customers.IncompleteLocation");
        customer.UpdateFieldProfile(new(CustomerSegment.Retail, null, null, null, null, null, null)).IsSuccess.ShouldBeTrue();
    }
}
