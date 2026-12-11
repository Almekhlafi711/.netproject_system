using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Approvals;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Governance;

/// <summary>
/// شرطا الصناديق في الاستعلام (<see cref="ApprovalVisibility"/>) يطابقان قاعدة القرار نفسها (<see cref="ApprovalAuthority"/>)
/// لكل دور وصلاحية ونطاق وطلب: فما يُعدّ في «بانتظار قراري» هو بالضبط ما يقبل المحرك القرار فيه، وما يُرى هو طلباتي وما في
/// نطاق اعتمادي.
/// </summary>
public sealed class ApprovalVisibilityTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Me = Guid.NewGuid(), Company = Guid.NewGuid(), Branch = Guid.NewGuid(), Team = Guid.NewGuid();

    private static readonly string[][] RoleSets =
    [
        [Roles.GeneralManager], [Roles.FinanceManager], [Roles.SalesManager], [Roles.FieldSupervisor], [Roles.SalesRep],
        [Roles.SalesManager, Roles.FieldSupervisor], [],
    ];

    private static readonly string[][] PermissionSets =
    [
        [], [Permissions.Governance.ApprovalsDecide], [Permissions.Governance.ApprovalsDecide, Permissions.Field.ClosingApprove],
        [Permissions.Governance.ApprovalsDecide, Permissions.Profitability.RecommendationsDecide],
        [Permissions.Governance.ApprovalsDecide, Permissions.Field.ClosingApprove, Permissions.Profitability.RecommendationsDecide],
        [Permissions.Governance.ApprovalsDecide, Permissions.Inventory.VarianceApprove],
    ];

    private static readonly string[] Types =
    [
        ApprovalTypes.SalesInvoice, ApprovalTypes.SalesReturn, ApprovalTypes.Expense, ApprovalTypes.DailyClosing, ApprovalTypes.Custody,
        ApprovalTypes.PartnerOrder, ApprovalTypes.Recommendation, ApprovalTypes.TransferVariance,
    ];

    [Fact]
    public void BoxFilters_MatchTheDecisionRule_ForEveryRoleScopeAndRequest()
    {
        var requests = Requests().ToList();
        var checks = 0;
        foreach (var roles in RoleSets)
        {
            foreach (var permissions in PermissionSets)
            {
                var user = new User(roles, permissions);
                var viewer = ApprovalViewer.Of(user);
                var decidable = ApprovalVisibility.Decidable(viewer).Compile();
                var visible = ApprovalVisibility.Visible(viewer).Compile();
                foreach (var r in requests)
                {
                    var authority = ApprovalAuthority.For(roles, Company, Branch, Team, r);
                    var canDecide = r.Status == ApprovalStatus.Pending && !r.IsParty(Me) && authority >= r.CurrentLevel
                                    && ApprovalAuthority.Permitted(user.HasPermission, r.Type);
                    var where = $"[{string.Join("+", roles)}] بصلاحيات [{string.Join("+", permissions)}] على {r.Type} م{r.CurrentLevel} {r.Status}";
                    decidable(r).ShouldBe(canDecide, $"القرار: {where}");
                    visible(r).ShouldBe(r.CompanyId == Company && (r.RequestedById == Me || authority > 0), $"الرؤية: {where}");
                    checks++;
                }
            }
        }

        checks.ShouldBeGreaterThan(80_000);
    }

    /// <summary>كل تركيبة: الشركة والفرع والفريق (أو بلا فريق)، ومنشئه أنا أو غيري، وأنا طرف فيه أو لا، والمستوى الحالي، والنوع، ومعلّق أو محسوم.</summary>
    private static IEnumerable<ApprovalRequest> Requests()
    {
        foreach (var company in new[] { Company, Guid.NewGuid() })
        foreach (var branch in new[] { Branch, Guid.NewGuid() })
        foreach (var team in new Guid?[] { Team, Guid.NewGuid(), null })
        foreach (var requester in new[] { Me, Guid.NewGuid() })
        foreach (var parties in new[] { Array.Empty<Guid>(), [Me] })
        foreach (var level in new[] { 1, 2, 3 })
        foreach (var type in Types)
        foreach (var decided in new[] { false, true })
        {
            var request = ApprovalRequest.Submit(
                Guid.NewGuid(), type, Guid.NewGuid(), "طلب", null, "سبب", 1000, 1000, company, branch, team, requester, "المنشئ", 3, level, Now,
                TimeSpan.FromHours(24), parties);
            if (decided)
            {
                request.Decide(new Approver(Guid.NewGuid(), "الإدارة", ApprovalLevels.Executive), Decision.Reject, "سبب", Now, TimeSpan.FromHours(24));
            }

            yield return request;
        }
    }

    private sealed class User(string[] roles, string[] permissions) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid UserId => Me;

        public string? UserName => "viewer";

        public string? FullName => "viewer";

        public DataScope Scope => new(ScopeLevel.Team, Company, Branch, Team, null, Me);

        public string? DeviceId => null;

        public IReadOnlyCollection<string> Roles => roles;

        public bool HasPermission(string permission) => permissions.Contains(permission);
    }
}
