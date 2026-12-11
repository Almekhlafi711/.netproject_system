using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Variances;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

/// <summary>سطر في قائمة حالات فروق الاستلام.</summary>
public sealed record VarianceSummary(
    Guid Id, string Number, Guid TransferId, string TransferNumber, int Round, VarianceStatus Status, string FromName, string ToName,
    string SenderName, string ReceiverName, StatementStatus StatementStatus, DateTime? StatementDueAtUtc, VarianceFollowUp FollowUp,
    ResponsibilityStatus ResponsibilityStatus, [property: CostData] decimal DocumentValue, decimal Shortage, decimal Overage, DateTime CreatedAtUtc);

/// <summary>سطر صنف في الحالة: الكميات منفصلة دون مقاصة، ومكان البضاعة وحالتها منفصلان عن المسؤولية.</summary>
public sealed record VarianceLineResponse(
    Guid ProductId, string ProductCode, string ProductName, decimal Dispatched, decimal Reported, decimal Shortage, decimal Overage,
    VarianceReason Reason, GoodsPlace Place, GoodsCondition Condition, ClaimedParty ClaimedAgainst, LossAttribution Attribution,
    bool UnknownSource, [property: CostData] decimal UnitCost, [property: CostData] decimal Value);

/// <summary>حركة مخزون نتجت عن تسوية الحالة.</summary>
public sealed record VarianceMovement(
    Guid LocationId, string ProductName, decimal Quantity, [property: CostData] decimal UnitCost, string ByName, DateTime OccurredAtUtc);

/// <summary>تفصيل حالة الفرق: الأطراف، الإفادة، التقييم، القرار، والحركات.</summary>
public sealed record VarianceDetail(
    VarianceSummary Summary, string? ReceiveNote, string CustodyHolderName, string StatementPartyName, string? StatementNote,
    DateTime? StatementRequestedAtUtc, DateTime? StatementAtUtc, string? ResponsibilityNote, FinancialLiability FinancialLiability,
    string Evaluation, string? DecidedByName, string? DecisionNote, DateTime? DecidedAtUtc, DateTime? SettledAtUtc, string? FailureReason,
    bool CanSubmitStatement, bool CanRetry, IReadOnlyList<VarianceLineResponse> Lines, IReadOnlyList<VarianceMovement> Movements);

public sealed record GetVariancesQuery(VarianceStatus? Status) : IQuery<IReadOnlyList<VarianceSummary>>;

public sealed record GetVarianceQuery(Guid Id) : IQuery<VarianceDetail>;

internal static class VarianceProjection
{
    public static VarianceSummary Summary(TransferVariance v) => new(
        v.Id, v.Number, v.TransferId, v.TransferNumber, v.Round, v.Status, v.FromName, v.ToName, v.SenderName, v.ReceiverName,
        v.StatementStatus, v.StatementDueAtUtc, v.FollowUp, v.ResponsibilityStatus, v.DocumentValue,
        v.Lines.Sum(l => l.Shortage), v.Lines.Sum(l => l.Overage), v.CreatedAtUtc);
}

internal sealed class GetVariancesHandler(IInventoryDbContext db) : IQueryHandler<GetVariancesQuery, IReadOnlyList<VarianceSummary>>
{
    public async Task<Result<IReadOnlyList<VarianceSummary>>> Handle(GetVariancesQuery query, CancellationToken cancellationToken)
    {
        var variances = db.Variances.AsNoTracking().Include(v => v.Lines).AsQueryable();
        if (query.Status is { } status)
        {
            variances = variances.Where(v => v.Status == status);
        }

        var rows = await variances.OrderByDescending(v => v.CreatedAtUtc).Take(200).ToListAsync(cancellationToken);
        return rows.Select(VarianceProjection.Summary).ToList();
    }
}

internal sealed class GetVarianceHandler(IInventoryDbContext db, ICurrentUser user) : IQueryHandler<GetVarianceQuery, VarianceDetail>
{
    public async Task<Result<VarianceDetail>> Handle(GetVarianceQuery query, CancellationToken cancellationToken)
    {
        var v = await db.Variances.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (v is null)
        {
            return InventoryErrors.VarianceNotFound;
        }

        // الحركات على موقع الفروق على مستوى الفرع، فلا يراها المندوب بنطاقه؛ وقد اجتاز نطاق الحالة نفسها
        var movements = await db.Movements.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
            .Where(m => m.CompanyId == v.CompanyId && m.DocumentKind == TransferVariance.DocumentKind && m.DocumentId == v.Id)
            .OrderBy(m => m.OccurredAtUtc)
            .Select(m => new VarianceMovement(m.LocationId, m.ProductName, m.Quantity, m.UnitCost, m.ByName, m.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return new VarianceDetail(
            VarianceProjection.Summary(v), v.ReceiveNote, v.CustodyHolderName, v.StatementPartyName, v.StatementNote,
            v.StatementRequestedAtUtc, v.StatementAtUtc, v.ResponsibilityNote, v.FinancialLiability,
            user.HasPermission(Permissions.Catalog.CostRead) ? v.Evaluation : WithoutCost(v.Evaluation),
            v.DecidedByName, v.DecisionNote, v.DecidedAtUtc, v.SettledAtUtc, v.FailureReason,
            v.Status == VarianceStatus.AwaitingStatement && v.StatementPartyId == user.UserId,
            v.Status == VarianceStatus.SettlementFailed && user.HasPermission(Permissions.Inventory.VarianceApprove) && !v.IsParty(user.UserId),
            v.Lines.OrderBy(l => l.ProductName).Select(l => new VarianceLineResponse(
                l.ProductId, l.ProductCode, l.ProductName, l.Dispatched, l.Reported, l.Shortage, l.Overage, l.Reason, l.Place, l.Condition,
                l.ClaimedAgainst, l.Attribution, l.UnknownSource, l.UnitCost, l.Value)).ToList(),
            movements);
    }

    /// <summary>
    /// التقييم بلا ما يكشف التكلفة لمن لا يملك قراءتها (F3.13): قيمة كل صنف وقيمة المستند والتراكمي اليومي وحدود القيمة
    /// بالريال. تبقى النسب والكميات وأسباب المنع وإصدار كل سياسة.
    /// </summary>
    internal static string WithoutCost(string evaluation)
    {
        if (JsonNode.Parse(evaluation) is not JsonObject root)
        {
            return evaluation;
        }

        root.Remove("DocumentValue");
        root.Remove("DailyUsedBefore");
        if (root["Policy"] is JsonObject policy)
        {
            foreach (var money in new[] { "LineMaxValue", "DocumentMaxValue", "DailyMaxValue" })
            {
                if (policy[money] is JsonObject limit)
                {
                    limit.Remove("Value");
                }
            }
        }

        if (root["Lines"] is JsonArray lines)
        {
            foreach (var line in lines.OfType<JsonObject>())
            {
                line.Remove("Value");
            }
        }

        return root.ToJsonString();
    }
}
