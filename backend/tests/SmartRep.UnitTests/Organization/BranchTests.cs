using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;

namespace SmartRep.UnitTests.Organization;

/// <summary>الفرع والشركة نسختا قراءة من مجال المحاسبة في الـ ERP (ADR-0007، قرارات الوحدة 1).</summary>
public sealed class BranchTests
{
    private const string Accounting = "accounting";
    private static readonly DateTime T0 = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid CompanyId = Guid.NewGuid();

    private static BranchSourceData Data(string code = " adn ", string name = " فرع عدن ", bool active = true, string? costCenter = "CC-200") =>
        new(code, name, "عدن", null, " ", costCenter, active);

    private static Branch NewBranch(bool active = true) =>
        Branch.FromSource(CompanyId, "20", Accounting, Data(active: active), T0, T0).Value;

    [Fact]
    public void FromSource_NormalizesAndLinksToTheErpRecord()
    {
        var branch = NewBranch();

        (branch.Code, branch.Name, branch.CostCenterCode, branch.Phone).ShouldBe(("ADN", "فرع عدن", "CC-200", null));
        (branch.ExternalId, branch.SourceSystem, branch.SourceModifiedAtUtc, branch.SyncedAtUtc).ShouldBe(("20", Accounting, T0, T0));
        branch.IsActive.ShouldBeTrue();
        branch.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("فرع-1")]
    [InlineData("B 01")]
    [InlineData("B_01")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")]
    public void CodeThatCannotNumberDocuments_IsRejected(string code) =>
        Branch.FromSource(CompanyId, "20", Accounting, Data(code: code), T0, T0).Error.Code.ShouldBe("Org.InvalidBranchCode");

    [Fact]
    public void OlderOrSameVersion_IsNotApplied()
    {
        var branch = NewBranch();

        branch.ApplyFromSource("20", Accounting, Data(name: "اسم قديم"), T0, T0.AddHours(1)).Value.ShouldBe(BranchSourceChange.Unchanged);
        branch.ApplyFromSource("20", Accounting, Data(name: "اسم أقدم"), T0.AddMinutes(-5), T0.AddHours(1)).Value.ShouldBe(BranchSourceChange.Unchanged);
        branch.Name.ShouldBe("فرع عدن");

        branch.ApplyFromSource("20", Accounting, Data(name: "فرع عدن الرئيسي", costCenter: "CC-210"), T0.AddMinutes(1), T0.AddHours(1))
            .Value.ShouldBe(BranchSourceChange.Updated);
        (branch.Name, branch.CostCenterCode, branch.SourceModifiedAtUtc).ShouldBe(("فرع عدن الرئيسي", "CC-210", T0.AddMinutes(1)));
    }

    [Fact]
    public void DeactivationInTheErp_IsAccepted_AndRaisesTheAlertEvent_D4()
    {
        var branch = NewBranch();

        branch.ApplyFromSource("20", Accounting, Data(active: false), T0.AddMinutes(1), T0.AddHours(1)).Value.ShouldBe(BranchSourceChange.Deactivated);

        branch.IsActive.ShouldBeFalse();
        var raised = branch.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<BranchDeactivatedEvent>();
        (raised.BranchId, raised.CompanyId, raised.Code).ShouldBe((branch.Id, CompanyId, "ADN"));

        branch.ApplyFromSource("20", Accounting, Data(active: true), T0.AddMinutes(2), T0.AddHours(2)).Value.ShouldBe(BranchSourceChange.Reactivated);
        branch.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void ABranchCreatedInactive_RaisesNoAlert() =>
        NewBranch(active: false).DomainEvents.ShouldBeEmpty();

    [Fact]
    public void ALinkedBranch_IsNeverRelinkedToAnotherErpRecord()
    {
        var branch = NewBranch();

        branch.ApplyFromSource("99", Accounting, Data(), T0.AddMinutes(1), T0.AddHours(1)).Error.Code.ShouldBe("Org.BranchLinkedElsewhere");
        branch.ExternalId.ShouldBe("20");
    }

    [Fact]
    public void Company_LinksOnlyWhenTheErpCodeMatchesTheInstallation_ThenFollowsTheErp()
    {
        var company = Company.Create(" demo ", "اسم مؤقت");

        company.ApplyFromSource("1", Accounting, "OTHER", "شركة أخرى", "111", true, T0, T0).Error.Code.ShouldBe("Org.CompanyCodeMismatch");
        company.ExternalId.ShouldBeNull();

        company.ApplyFromSource("1", Accounting, "Demo", " شركة التوزيع ", " 300-555-0001 ", true, T0, T0).Value.ShouldBeTrue();
        (company.Code, company.Name, company.TaxNumber, company.ExternalId).ShouldBe(("DEMO", "شركة التوزيع", "300-555-0001", "1"));

        company.ApplyFromSource("1", Accounting, "DEMO", "قديم", null, true, T0, T0.AddHours(1)).Value.ShouldBeFalse();
        company.ApplyFromSource("2", Accounting, "DEMO", "سجل آخر", null, true, T0.AddDays(1), T0.AddDays(1)).Error.ShouldBe(OrganizationErrors.CompanyLinkedElsewhere);
        company.Name.ShouldBe("شركة التوزيع");
    }
}
