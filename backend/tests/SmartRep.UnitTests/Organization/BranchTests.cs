using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;

namespace SmartRep.UnitTests.Organization;

public sealed class BranchTests
{
    private static Branch NewBranch() => Branch.Create(Guid.NewGuid(), " b01 ", " فرع صنعاء ", "صنعاء", null, null);

    [Fact]
    public void Create_NormalizesCodeAndName()
    {
        var branch = NewBranch();

        branch.Code.ShouldBe("B01");
        branch.Name.ShouldBe("فرع صنعاء");
        branch.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Create_RaisesBranchCreatedEvent()
    {
        var branch = NewBranch();

        var domainEvent = branch.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<BranchCreatedDomainEvent>();
        domainEvent.BranchId.ShouldBe(branch.Id);
    }

    [Fact]
    public void Deactivate_WithActiveChildren_IsRejected()
    {
        var branch = NewBranch();

        var result = branch.Deactivate(hasActiveChildren: true);

        result.Error.ShouldBe(OrganizationErrors.BranchHasActiveChildren);
        branch.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Deactivate_Twice_IsRejected()
    {
        var branch = NewBranch();
        branch.Deactivate(hasActiveChildren: false).IsSuccess.ShouldBeTrue();

        branch.Deactivate(hasActiveChildren: false).Error.ShouldBe(OrganizationErrors.AlreadyInactive);
    }
}
