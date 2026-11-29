using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Domain;
using SmartRep.Profitability.Domain.Costs;
using SmartRep.Profitability.Domain.Ledger;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Profitability.Application.Costs;

// ============================================================================
// معاملات التكلفة (FR-23): يضبطها المدير المالي وحده (BR-13) بتاريخ سريان، ولا تُعدَّل نسخة سارية أبداً؛
// التغيير نسخة جديدة تبدأ من اليوم أو بعده، فلا يُعاد احتساب الماضي (BR-14)، وكل قيد يحفظ نسخته (BR-16).
// ============================================================================

/// <summary>
/// يحدد نسخة كل معامل السارية في تاريخ عملية. يحمّل نسخ الشركة مرة واحدة في النطاق (Scope)،
/// فالاحتساب الأولي لآلاف العمليات لا يستعلم القاعدة لكل عملية.
/// </summary>
public sealed class ParameterResolver(IProfitabilityDbContext db)
{
    private readonly Dictionary<Guid, List<CostParameter>> _cache = [];

    public async Task<ParameterSet> ForAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken)
    {
        if (!_cache.TryGetValue(companyId, out var versions))
        {
            versions = await db.CostParameters.IgnoreQueryFilters([QueryFilters.DataScope]).AsNoTracking()
                .Where(p => p.CompanyId == companyId)
                .ToListAsync(cancellationToken);
            _cache[companyId] = versions;
        }

        var values = new Dictionary<string, (Guid, decimal)>();
        foreach (var group in versions.GroupBy(v => v.Key))
        {
            // السارية في التاريخ؛ وإن سبقت العملية أول نسخة (تاريخ قديم) فأقدم نسخة معروفة
            var version = group.Where(v => v.CoversDate(date)).OrderByDescending(v => v.EffectiveFrom).FirstOrDefault()
                          ?? group.OrderBy(v => v.EffectiveFrom).First();
            values[group.Key] = (version.Id, version.Value);
        }

        return new ParameterSet(values);
    }

    /// <summary>بعد حفظ نسخة جديدة يُعاد التحميل في الطلب التالي.</summary>
    public void Invalidate(Guid companyId) => _cache.Remove(companyId);
}

public sealed record CostParameterVersion(Guid Id, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string SetByName, string? Note, DateTime SetAtUtc);

public sealed record CostParameterView(
    string Key, string Name, string Unit, string Nature, string Basis, decimal Default,
    CostParameterVersion? Current, CostParameterVersion? Upcoming, int EntriesUsingCurrent, IReadOnlyList<CostParameterVersion> History);

public sealed record GetCostParametersQuery : IQuery<IReadOnlyList<CostParameterView>>;

internal sealed class GetCostParametersHandler(IProfitabilityDbContext db, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetCostParametersQuery, IReadOnlyList<CostParameterView>>
{
    public async Task<Result<IReadOnlyList<CostParameterView>>> Handle(GetCostParametersQuery query, CancellationToken cancellationToken)
    {
        var today = ProfitClock.Today(time);
        var versions = await db.CostParameters.AsNoTracking().Where(p => p.CompanyId == user.Scope.CompanyId)
            .OrderByDescending(p => p.EffectiveFrom)
            .ToListAsync(cancellationToken);

        // أثر كل نسخة (BR-16): عدد القيود المحتسبة بها. التوليفات المميزة لمراجع المعاملات عشرات فقط،
        // فتُجمَّع في استعلام واحد وتُفكَّك في الذاكرة بدل مسح الدفتر كله لكل معامل
        var combos = await db.Entries.Where(e => e.ParameterRefs != null)
            .GroupBy(e => e.ParameterRefs!)
            .Select(g => new { Refs = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var usage = new Dictionary<string, int>();
        foreach (var combo in combos)
        {
            foreach (var token in combo.Refs.Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct())
            {
                usage[token] = usage.GetValueOrDefault(token) + combo.Count;
            }
        }

        var views = new List<CostParameterView>();
        foreach (var def in CostKeys.All)
        {
            var mine = versions.Where(v => v.Key == def.Key).ToList();
            var current = mine.FirstOrDefault(v => v.CoversDate(today));
            var upcoming = mine.Where(v => v.EffectiveFrom > today).OrderBy(v => v.EffectiveFrom).FirstOrDefault();
            views.Add(new CostParameterView(
                def.Key, def.Name, def.Unit, def.Nature.ToString(), def.Basis, def.Default,
                current is null ? null : Map(current), upcoming is null ? null : Map(upcoming),
                current is null ? 0 : usage.GetValueOrDefault(current.Id.ToString("N")[..8]),
                mine.Select(Map).ToList()));
        }

        return views;
    }

    private static CostParameterVersion Map(CostParameter p) =>
        new(p.Id, p.Value, p.EffectiveFrom, p.EffectiveTo, p.SetByName, p.Note, p.CreatedAtUtc);
}

public sealed record SetCostParameterCommand(string Key, decimal Value, DateOnly EffectiveFrom, string? Note) : ICommand<Guid>;

internal sealed class SetCostParameterValidator : AbstractValidator<SetCostParameterCommand>
{
    public SetCostParameterValidator()
    {
        RuleFor(c => c.Key).NotEmpty().Must(k => CostKeys.Find(k) is not null).WithMessage("معامل التكلفة غير معروف.");
        RuleFor(c => c.Value).GreaterThanOrEqualTo(0).LessThan(100_000_000);
        RuleFor(c => c.Value).LessThanOrEqualTo(100).When(c => c.Key is CostKeys.Commission or CostKeys.CapitalRate).WithMessage("النسبة بين 0 و100.");
        RuleFor(c => c.Value).InclusiveBetween(1, 31).When(c => c.Key == CostKeys.WorkDays).WithMessage("أيام العمل بين 1 و31.");
        RuleFor(c => c.Value).GreaterThanOrEqualTo(1).When(c => c.Key == CostKeys.EstimatedVisitsPerDay).WithMessage("زيارة واحدة يومياً على الأقل.");
        RuleFor(c => c.Note).MaximumLength(300);
    }
}

/// <summary>
/// نسخة جديدة لمعامل (BR-13: المدير المالي وحده عبر صلاحية الضبط). تبدأ من اليوم أو بعده (BR-14)،
/// وبعد آخر نسخة قائمة، فتُغلق السابقة في اليوم السابق لسريانها، ولا تتداخل نسختان.
/// </summary>
internal sealed class SetCostParameterHandler(IProfitabilityDbContext db, ICurrentUser user, ParameterResolver resolver, TimeProvider time)
    : ICommandHandler<SetCostParameterCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SetCostParameterCommand command, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId!.Value;
        if (command.EffectiveFrom < ProfitClock.Today(time))
        {
            return ProfitabilityErrors.PastEffectiveDate;
        }

        var latest = await db.CostParameters
            .Where(p => p.CompanyId == companyId && p.Key == command.Key)
            .OrderByDescending(p => p.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest is not null && latest.EffectiveFrom >= command.EffectiveFrom)
        {
            return ProfitabilityErrors.VersionExists(latest.EffectiveFrom);
        }

        var created = CostParameter.Create(companyId, command.Key, command.Value, command.EffectiveFrom, user.FullName ?? "المدير المالي", command.Note);
        if (created.IsFailure)
        {
            return created.Error;
        }

        latest?.CloseBefore(command.EffectiveFrom);
        db.CostParameters.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        resolver.Invalidate(companyId);
        return created.Value.Id;
    }
}

/// <summary>تاريخ اليوم بتوقيت الشركة (اليمن UTC+3).</summary>
public static class ProfitClock
{
    public static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
}
