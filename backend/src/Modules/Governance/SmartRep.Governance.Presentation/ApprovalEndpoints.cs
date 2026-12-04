using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Approvals;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Approvals;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Governance.Presentation;

public sealed record DecideBody(ApprovalDecision Decision, string? Note);

/// <summary>مركز الاعتمادات تحت <c>/api/v1/gov/approvals</c> (FR-38، UC-21).</summary>
public static class ApprovalEndpoints
{
    private const int DefaultPageSize = 50;

    public static void Map(IEndpointRouteBuilder api)
    {
        // كل مستخدم يرى طلباته، والمعتمِدون يرون نطاقهم؛ القرار نفسه يشترط صلاحية الاعتماد
        var approvals = api.MapGroup("gov/approvals").WithTags("Governance - Approvals").RequireAuthorization();

        approvals.MapGet("", async (ApprovalBox? box, string? type, int? page, int? pageSize, IQueryHandler<GetApprovalsQuery, ApprovalPage> h, CancellationToken ct) =>
                (await h.Handle(new GetApprovalsQuery(box ?? ApprovalBox.Mine, type, new PageRequest(page ?? 1, pageSize ?? DefaultPageSize)), ct)).ToOk())
            .WithSummary("صندوق الاعتمادات: بانتظار قراري، كل المعلّق، طلباتي، المحسوم؛ صفحة بعددها الكلي وعدد كل نوع في الصندوق");

        approvals.MapGet("stats", async (IQueryHandler<GetApprovalStatsQuery, ApprovalStats> h, CancellationToken ct) => (await h.Handle(new GetApprovalStatsQuery(), ct)).ToOk())
            .WithSummary("إحصاءات الاعتماد: بانتظاري، المتأخر، المصعَّد، متوسط زمن القرار");

        approvals.MapPost("{id:guid}/decide", async (Guid id, DecideBody b, ICommandHandler<DecideApprovalCommand, DecisionResult> h, CancellationToken ct) =>
                (await h.Handle(new DecideApprovalCommand(id, b.Decision, b.Note), ct)).ToOk())
            .RequirePermission(Permissions.Governance.ApprovalsDecide)
            .WithSummary("قرار: اعتماد (نهائي أو إحالة للمستوى التالي)، رفض، أو إعادة للتعديل");
    }
}
