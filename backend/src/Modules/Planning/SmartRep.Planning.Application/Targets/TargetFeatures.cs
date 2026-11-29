using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Application.Shared;
using SmartRep.Planning.Domain;
using SmartRep.Planning.Domain.Targets;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Planning.Application.Targets;

// ============================================================================
// الأهداف (FR-08): هدف شهري لكل مندوب بالقيمة والكمية موزعاً على فئات المنتجات، ومتابعة إنجازه من الفواتير المرحّلة:
// بالقيمة وبالكمية وبالمزيج (ما بلغه في كل فئة بحد أقصى هدفها؛ الزائد في فئة لا يعوّض نقص أخرى)، مقابل وتيرة الشهر.
// ============================================================================

public sealed record TargetLineResponse(
    string Category, decimal Amount, decimal Quantity, decimal SharePercent, decimal ActualAmount = 0, decimal ActualQuantity = 0, decimal Achievement = 0);

/// <summary>إنجاز الهدف: المحقق ونسبته بالقيمة والكمية والمزيج، ووتيرة الشهر (نسبة أيام العمل المنقضية).</summary>
public sealed record TargetProgress(
    decimal ActualAmount, decimal ActualQuantity, decimal AmountAchievement, decimal QuantityAchievement, decimal MixAchievement, decimal Pace,
    decimal OffTargetSales);

public sealed record TargetResponse(
    Guid Id, Guid RepId, string RepName, DateOnly Month, decimal AmountTarget, decimal QuantityTarget, TargetStatus Status,
    string SetByName, string? ApprovedByName, DateTime? ApprovedAtUtc, string? Notes, IReadOnlyList<TargetLineResponse> Lines,
    bool CanEdit, bool CanApprove, TargetProgress? Progress = null);

public sealed record GetTargetsQuery(DateOnly Month) : IQuery<IReadOnlyList<TargetResponse>>;

internal sealed class GetTargetsHandler(IPlanningDbContext db, ICurrentUser user, SmartRep.Application.Abstractions.Directory.ISalesDirectory sales, TimeProvider time)
    : IQueryHandler<GetTargetsQuery, IReadOnlyList<TargetResponse>>
{
    public async Task<Result<IReadOnlyList<TargetResponse>>> Handle(GetTargetsQuery query, CancellationToken cancellationToken)
    {
        var month = SalesTarget.MonthOf(query.Month);
        var targets = db.SalesTargets.AsNoTracking().Include(t => t.Lines).Where(t => t.Month == month);

        // المندوب يرى هدفه المعتمد فقط
        if (user.Scope.Level == ScopeLevel.Own)
        {
            targets = targets.Where(t => t.Status == TargetStatus.Approved);
        }

        var rows = await targets.OrderBy(t => t.RepName).ToListAsync(cancellationToken);
        var canManage = user.HasPermission(Permissions.Planning.TargetsManage);
        var canApprove = user.HasPermission(Permissions.Planning.Approve);

        // المحقق من الفواتير المرحّلة في الشهر (حتى اليوم للشهر الجاري)، ووتيرة الشهر بأيام العمل (الجمعة عطلة)
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
        var monthEnd = month.AddMonths(1).AddDays(-1);
        var to = today < monthEnd ? today : monthEnd;
        var actuals = month > today ? [] : await sales.GetRepCategoryActualsAsync(rows.Select(r => r.RepId).Distinct().ToList(), month, to, cancellationToken);
        static int WorkDays(DateOnly from, DateOnly until) =>
            until < from ? 0 : Enumerable.Range(0, until.DayNumber - from.DayNumber + 1).Count(d => from.AddDays(d).DayOfWeek != DayOfWeek.Friday);
        var pace = month > today ? 0 : Math.Round((decimal)WorkDays(month, to) / Math.Max(1, WorkDays(month, monthEnd)) * 100, 1);

        return rows.Select(t =>
        {
            var mine = actuals.Where(a => a.RepId == t.RepId).ToList();
            decimal Pct(decimal part, decimal whole) => whole > 0 ? Math.Round(part / whole * 100, 1) : 0;
            var lines = t.Lines.OrderByDescending(l => l.Amount).Select(l =>
            {
                var actual = mine.Where(a => a.Category == l.Category).Sum(a => a.NetSales);
                var qty = mine.Where(a => a.Category == l.Category).Sum(a => a.Quantity);
                return new TargetLineResponse(l.Category, l.Amount, l.Quantity, Pct(l.Amount, t.AmountTarget), Math.Round(actual, 0), qty, Pct(actual, l.Amount));
            }).ToList();
            var actualAmount = mine.Sum(a => a.NetSales);
            // فئة صافيها سالب (مرتجعاتها أكثر من بيعها) لا تُنقص تغطية غيرها — كما في سلامة الأهداف بالربحية
            var mix = Pct(lines.Sum(l => Math.Min(Math.Max(0, l.ActualAmount), l.Amount)), lines.Sum(l => l.Amount));
            var offTarget = mine.Where(a => t.Lines.All(l => l.Category != a.Category)).Sum(a => a.NetSales);
            var progress = new TargetProgress(
                Math.Round(actualAmount, 0), mine.Sum(a => a.Quantity), Pct(actualAmount, t.AmountTarget), Pct(mine.Sum(a => a.Quantity), t.QuantityTarget),
                mix, pace, Math.Round(offTarget, 0));
            return new TargetResponse(
                t.Id, t.RepId, t.RepName, t.Month, t.AmountTarget, t.QuantityTarget, t.Status, t.SetByName, t.ApprovedByName, t.ApprovedAtUtc, t.Notes, lines,
                canManage && t.Status == TargetStatus.Draft,
                canApprove && t.Status == TargetStatus.Draft && t.SetById != user.UserId,
                progress);
        }).ToList();
    }
}

/// <summary>إنشاء هدف المندوب للشهر أو تعديل مسودته (أمر واحد يكفي الواجهة).</summary>
public sealed record SaveTargetCommand(Guid RepId, DateOnly Month, IReadOnlyList<MixInput> Mix, string? Notes) : ICommand<Guid>;

internal sealed class SaveTargetValidator : AbstractValidator<SaveTargetCommand>
{
    public SaveTargetValidator()
    {
        RuleFor(c => c.RepId).NotEmpty().WithMessage("اختر المندوب.");
        RuleFor(c => c.Mix).NotEmpty().WithMessage("أضف فئة واحدة على الأقل لمزيج المنتجات.").Must(m => m.Count <= 30);
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class SaveTargetHandler(IPlanningDbContext db, PlanningAccess access) : ICommandHandler<SaveTargetCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveTargetCommand command, CancellationToken cancellationToken)
    {
        var rep = await access.FindRepAsync(command.RepId, cancellationToken);
        if (rep.IsFailure)
        {
            return rep.Error;
        }

        var month = SalesTarget.MonthOf(command.Month);
        var existing = await db.SalesTargets.Include(t => t.Lines).FirstOrDefaultAsync(t => t.RepId == command.RepId && t.Month == month, cancellationToken);
        if (existing is not null)
        {
            var updated = existing.SetMix(command.Mix, command.Notes);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return existing.Id;
        }

        var r = rep.Value;
        var created = SalesTarget.Create(r.CompanyId, r.BranchId, new(r.Id, r.Name), r.TeamId, month, command.Mix, command.Notes, access.Me);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.SalesTargets.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

public sealed record ApproveTargetCommand(Guid Id) : ICommand;

internal sealed class ApproveTargetHandler(IPlanningDbContext db, PlanningAccess access, TimeProvider time) : ICommandHandler<ApproveTargetCommand>
{
    public async Task<Result> Handle(ApproveTargetCommand command, CancellationToken cancellationToken)
    {
        var target = await db.SalesTargets.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (target is null)
        {
            return Result.Failure(PlanningErrors.TargetNotFound);
        }

        var result = target.Approve(access.Me, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

/// <summary>
/// نسخ أهداف الشهر السابق لكل مندوب ليس له هدف في الشهر الجديد، مع نسبة نمو (مثلاً +5%).
/// الأهداف المنسوخة مسودات تحتاج اعتماداً، فلا يُثبَّت شيء تلقائياً.
/// </summary>
public sealed record CopyTargetsCommand(DateOnly Month, decimal GrowthPercent) : ICommand<int>;

internal sealed class CopyTargetsValidator : AbstractValidator<CopyTargetsCommand>
{
    public CopyTargetsValidator() => RuleFor(c => c.GrowthPercent).InclusiveBetween(-50, 100).WithMessage("نسبة النمو بين -50% و100%.");
}

internal sealed class CopyTargetsHandler(IPlanningDbContext db, PlanningAccess access) : ICommandHandler<CopyTargetsCommand, int>
{
    public async Task<Result<int>> Handle(CopyTargetsCommand command, CancellationToken cancellationToken)
    {
        var month = SalesTarget.MonthOf(command.Month);
        var previous = month.AddMonths(-1);
        var source = await db.SalesTargets.AsNoTracking().Include(t => t.Lines).Where(t => t.Month == previous).ToListAsync(cancellationToken);
        var existing = await db.SalesTargets.AsNoTracking().Where(t => t.Month == month).Select(t => t.RepId).ToListAsync(cancellationToken);
        var factor = 1 + (command.GrowthPercent / 100m);

        var count = 0;
        foreach (var t in source.Where(t => !existing.Contains(t.RepId)))
        {
            var rep = await access.FindRepAsync(t.RepId, cancellationToken);
            if (rep.IsFailure)
            {
                continue; // المندوب لم يعد نشطاً أو خرج من النطاق
            }

            var r = rep.Value;
            var mix = t.Lines.Select(l => new MixInput(l.Category, Math.Round(l.Amount * factor, 0), Math.Round(l.Quantity * factor, 0))).ToList();
            var created = SalesTarget.Create(r.CompanyId, r.BranchId, new(r.Id, r.Name), r.TeamId, month, mix, $"منسوخ من {previous:yyyy-MM} بنمو {command.GrowthPercent}%", access.Me);
            if (created.IsSuccess)
            {
                db.SalesTargets.Add(created.Value);
                count++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }
}
