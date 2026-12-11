using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Approvals;

// مركز الاعتمادات: صندوق القرار بحسب منظور المستخدم.

public sealed record ApprovalStepView(string Action, int Level, string LevelName, string ActorName, string? Note, DateTime AtUtc);

public sealed record ApprovalCard(
    Guid Id, string Type, Guid SourceId, string Title, string? Reference, string Reason, decimal Amount, decimal DocumentValue,
    string RequestedByName, DateTime RequestedAtUtc, int RequiredLevel, int CurrentLevel, string CurrentLevelName, string Status,
    DateTime DueAtUtc, bool Overdue, int EscalationCount, DateTime? DecidedAtUtc, string? DecidedByName, string? DecisionNote,
    string Execution, string? ExecutionError, DateTime? ExecutedAtUtc, bool CanDecide, bool IsMine, IReadOnlyList<ApprovalStepView> Steps);

/// <summary>عدد طلبات نوعٍ في صندوق أو في المعلّق.</summary>
public sealed record ApprovalTypeCount(string Type, int Count);

/// <summary>صفحة من صندوق: طلباتها، والعدد الكلي في الصندوق بمرشح النوع، والعدد لكل نوع في الصندوق كله.</summary>
public sealed record ApprovalPage(IReadOnlyList<ApprovalCard> Items, int Page, int PageSize, int TotalCount, IReadOnlyList<ApprovalTypeCount> ByType)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>منظور الصندوق: بانتظار قراري، كل المعلّق في نطاقي، طلباتي، المحسوم.</summary>
public enum ApprovalBox
{
    Mine = 0,
    Pending = 1,
    Requested = 2,
    History = 3,
}

public sealed record GetApprovalsQuery(ApprovalBox Box, string? Type, PageRequest Page) : IQuery<ApprovalPage>;

internal sealed class GetApprovalsHandler(IGovernanceDbContext db, ICurrentUser user, TimeProvider time) : IQueryHandler<GetApprovalsQuery, ApprovalPage>
{
    public async Task<Result<ApprovalPage>> Handle(GetApprovalsQuery query, CancellationToken cancellationToken)
    {
        var viewer = ApprovalViewer.Of(user);
        var requests = db.ApprovalRequests.AsNoTracking();

        // الصندوق شرطٌ في الاستعلام: «بانتظار قراري» يُصفّى بمن يستطيع القرار قبل الترقيم، فلا يحجبه ما لا يقرر فيه
        var box = query.Box switch
        {
            ApprovalBox.Mine => requests.Where(ApprovalVisibility.Decidable(viewer)),
            ApprovalBox.Requested => requests.Where(r => r.CompanyId == viewer.CompanyId && r.RequestedById == viewer.UserId),
            ApprovalBox.History => requests.Where(ApprovalVisibility.Visible(viewer)).Where(r => r.Status != ApprovalStatus.Pending),
            _ => requests.Where(ApprovalVisibility.Visible(viewer)).Where(r => r.Status == ApprovalStatus.Pending),
        };

        // العدد لكل نوع في الصندوق كله (أزرار التصفية)، ومنه العدد الكلي بمرشح النوع: استعلام تجميع واحد
        var byType = (await box.GroupBy(r => r.Type).Select(g => new { Type = g.Key, Count = g.Count() }).ToListAsync(cancellationToken))
            .OrderByDescending(t => t.Count).ThenBy(t => t.Type, StringComparer.Ordinal)
            .Select(t => new ApprovalTypeCount(t.Type, t.Count))
            .ToList();
        var filtered = string.IsNullOrWhiteSpace(query.Type) ? box : box.Where(r => r.Type == query.Type);
        var total = string.IsNullOrWhiteSpace(query.Type) ? byType.Sum(t => t.Count) : byType.FirstOrDefault(t => t.Type == query.Type)?.Count ?? 0;

        // معرّفات الصفحة أولاً من الفهرس بترتيبه نفسه (المهلة تصاعدياً، أو وقت القرار تنازلياً)، فيُقرأ منه بقدر الصفحة لا
        // الجدول كله ثم فرزه؛ والمعرّف بعد الوقت يثبّت الترتيب فلا يتكرر طلب بين صفحتين ولا يضيع. ثم تُحمَّل الصفحة وحدها بخطواتها
        var ordered = query.Box == ApprovalBox.History
            ? filtered.OrderByDescending(r => r.DecidedAtUtc).ThenByDescending(r => r.Id)
            : filtered.OrderBy(r => r.DueAtUtc).ThenBy(r => r.Id);
        var ids = await ordered.Skip(query.Page.Skip).Take(query.Page.SafePageSize).Select(r => r.Id).ToListAsync(cancellationToken);
        var rows = (await db.ApprovalRequests.AsNoTracking().Include(r => r.Steps).Include(r => r.Parties).Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken))
            .ToDictionary(r => r.Id);

        var now = time.GetUtcNow().UtcDateTime;
        var cards = ids.Select(id => Card(rows[id], now)).ToList();
        return new ApprovalPage(cards, query.Page.SafePage, query.Page.SafePageSize, total, byType);
    }

    private ApprovalCard Card(ApprovalRequest r, DateTime now)
    {
        var me = user.UserId;
        var authority = ApprovalAuthority.For(user.Roles, user.Scope.CompanyId, user.Scope.BranchId, user.Scope.TeamId, r);
        var canDecide = r.Status == ApprovalStatus.Pending && !r.IsParty(me) && authority >= r.CurrentLevel
                        && ApprovalAuthority.Permitted(user.HasPermission, r.Type);
        return new ApprovalCard(
            r.Id, r.Type, r.SourceId, r.Title, r.Reference, r.Reason, r.Amount, r.DocumentValue, r.RequestedByName, r.RequestedAtUtc,
            r.RequiredLevel, r.CurrentLevel, ApprovalLevels.Name(r.CurrentLevel), r.Status.ToString(), r.DueAtUtc,
            r.Status == ApprovalStatus.Pending && r.DueAtUtc < now, r.EscalationCount, r.DecidedAtUtc, r.DecidedByName, r.DecisionNote,
            r.Execution.ToString(), r.ExecutionError, r.ExecutedAtUtc, canDecide, r.RequestedById == me,
            r.Steps.OrderBy(s => s.AtUtc).Select(s => new ApprovalStepView(s.Action.ToString(), s.Level, ApprovalLevels.Name(s.Level), s.ActorName, s.Note, s.AtUtc)).ToList());
    }
}
