using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Staffing;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Identity.Presentation;

public sealed record MoveRepRequest(Guid? TeamId, string? Reason);

public sealed record SetSupervisorRequest(Guid? SupervisorId, string? Reason);

/// <summary>توزيع المناديب على الفرق وتكليف المشرفين تحت <c>/api/v1/staffing</c> (مدير المبيعات لفرعه).</summary>
public static class StaffingEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var staffing = api.MapGroup("staffing").WithTags("Staffing").RequirePermission(Permissions.Organization.TeamsAssign);

        staffing.MapGet("board", async (Guid? branchId, IQueryHandler<GetStaffingBoardQuery, StaffingBoard> h, CancellationToken ct) =>
                (await h.Handle(new GetStaffingBoardQuery(branchId), ct)).ToOk())
            .WithSummary("لوحة الفرق: كل فريق بمشرفه ومناديبه وعدد عملائهم، والمناديب بلا فريق، والتحذيرات");

        staffing.MapPut("reps/{repId:guid}/team", async (Guid repId, MoveRepRequest r, ICommandHandler<MoveRepCommand> h, CancellationToken ct) =>
                (await h.Handle(new MoveRepCommand(repId, r.TeamId, r.Reason), ct)).ToNoContent())
            .WithSummary("نقل مندوب إلى فريق (عملاؤه وخططه المفتوحة وطلباته المعلّقة تنتقل معه)");

        staffing.MapPut("teams/{teamId:guid}/supervisor", async (Guid teamId, SetSupervisorRequest r, ICommandHandler<SetTeamSupervisorCommand> h, CancellationToken ct) =>
                (await h.Handle(new SetTeamSupervisorCommand(teamId, r.SupervisorId, r.Reason), ct)).ToNoContent())
            .WithSummary("تكليف مشرف بقيادة فريق أو إعفاؤه");

        staffing.MapGet("history", async (Guid? branchId, IQueryHandler<GetStaffingHistoryQuery, IReadOnlyList<StaffingChangeView>> h, CancellationToken ct) =>
                (await h.Handle(new GetStaffingHistoryQuery(branchId), ct)).ToOk())
            .WithSummary("سجل التنقلات بين الفرق وتكليفات المشرفين");
    }
}
