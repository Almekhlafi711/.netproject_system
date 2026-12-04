using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Forecasting;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Forecasting;

/// <summary>قبول مدير المبيعات للتوصية: تُرفع لدورة الاعتماد (UC-21) ولا تُطبَّق قبل القرار النهائي.</summary>
public sealed record AcceptRecommendationCommand(Guid Id) : ICommand;

internal sealed class AcceptRecommendationHandler(IProfitabilityDbContext db, ICurrentUser user, TimeProvider time)
    : ICommandHandler<AcceptRecommendationCommand>
{
    public async Task<Result> Handle(AcceptRecommendationCommand command, CancellationToken cancellationToken)
    {
        var r = await db.Recommendations.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (r is null)
        {
            return Result.Failure(ProfitabilityErrors.RecommendationNotFound);
        }

        var name = user.FullName ?? user.UserName ?? "مدير المبيعات";
        var submitted = r.Submit(name, time.GetUtcNow().UtcDateTime);
        if (submitted.IsFailure)
        {
            return submitted;
        }

        // القبول وطلب الاعتماد في حفظ واحد (F2.2b)
        r.RequestApproval(new ApprovalRequestedEvent(
            ApprovalTypes.Recommendation, r.Id, r.Title, r.CenterName, r.Rationale.Split('\n').LastOrDefault() ?? r.Rationale,
            r.ExpectedMonthlyImpact, r.ExpectedMonthlyImpact, r.CompanyId, r.BranchId, r.TeamId, user.UserId, name));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
