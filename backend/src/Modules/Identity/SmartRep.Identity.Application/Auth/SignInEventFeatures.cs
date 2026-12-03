using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// ============================================================================
// سجل أحداث الدخول (UC-01، F1.5): عرضه لمن يملك قراءة المستخدمين، وحذف ما تجاوز مدة الاحتفاظ بمهمة ليلية.
// ============================================================================

/// <summary>محاولة دخول كما تعرضها شاشة السجل. <see cref="FullName"/> فارغ للاسم غير الموجود.</summary>
public sealed record SignInEventItem(
    Guid Id, DateTime AtUtc, Guid? UserId, string UserName, string? FullName, string Outcome, string? IpAddress, string DeviceId, string Platform);

/// <summary>
/// محاولات الدخول بالأحدث، بفلاتر: الحساب، والنتيجة، والفترة (UTC)، والبحث في الاسم المُدخل أو العنوان.
/// تظهر محاولات حسابات شركة القارئ، ومعها محاولات الأسماء غير الموجودة (لا شركة لها).
/// </summary>
public sealed record GetSignInEventsQuery(PageRequest Page, Guid? UserId, string? Outcome, DateTime? FromUtc, DateTime? ToUtc)
    : IQuery<PagedResult<SignInEventItem>>;

internal sealed class GetSignInEventsValidator : AbstractValidator<GetSignInEventsQuery>
{
    public GetSignInEventsValidator()
    {
        RuleFor(q => q.Outcome)
            .Must(o => o is null || (Enum.TryParse<SignInOutcome>(o, ignoreCase: true, out var outcome) && Enum.IsDefined(outcome)))
            .WithMessage($"نتيجة الدخول إحدى: {string.Join(" أو ", Enum.GetNames<SignInOutcome>())}.");
        RuleFor(q => q.ToUtc).Must((q, to) => !(q.FromUtc > to)).WithMessage("نهاية الفترة قبل بدايتها.");
    }
}

internal sealed class GetSignInEventsHandler(IIdentityDbContext db, ICurrentUser currentUser)
    : IQueryHandler<GetSignInEventsQuery, PagedResult<SignInEventItem>>
{
    /// <summary>حد الصفحة في هذا السجل (أصغر من الحد العام: السجل كبير والشاشة تعرض أحدثه).</summary>
    private const int MaxPageSize = 100;

    public async Task<Result<PagedResult<SignInEventItem>>> Handle(GetSignInEventsQuery query, CancellationToken cancellationToken)
    {
        var companyId = currentUser.Scope.CompanyId;
        var events = db.SignInEvents.AsNoTracking().Where(e => e.CompanyId == companyId || e.CompanyId == null);

        if (query.UserId is { } userId)
        {
            events = events.Where(e => e.UserId == userId);
        }

        if (query.Outcome is not null)
        {
            var outcome = Enum.Parse<SignInOutcome>(query.Outcome, ignoreCase: true);
            events = events.Where(e => e.Outcome == outcome);
        }

        if (query.FromUtc is { } from)
        {
            events = events.Where(e => e.CreatedAtUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            events = events.Where(e => e.CreatedAtUtc <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Page.Search))
        {
            var term = query.Page.Search.Trim();
            events = events.Where(e => e.UserName.Contains(term) || e.IpAddress!.Contains(term));
        }

        var pageSize = Math.Min(query.Page.SafePageSize, MaxPageSize);
        var total = await events.CountAsync(cancellationToken);
        var items = await events
            .OrderByDescending(e => e.CreatedAtUtc).ThenByDescending(e => e.Id)
            .Skip((query.Page.SafePage - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new SignInEventItem(
                e.Id, e.CreatedAtUtc, e.UserId, e.UserName,
                db.Users.Where(u => u.Id == e.UserId).Select(u => u.FullName).FirstOrDefault(),
                e.Outcome.ToString(), e.IpAddress, e.DeviceId, e.Platform))
            .ToListAsync(cancellationToken);

        return new PagedResult<SignInEventItem>(items, query.Page.SafePage, pageSize, total);
    }
}

// ---------------------------------------------------------------------------

/// <summary>حذف محاولات الدخول الأقدم من مدة الاحتفاظ (سياسة، الافتراضي 12 شهراً). يعيد عدد المحذوف.</summary>
public sealed record PurgeSignInEventsCommand : ICommand<int>;

internal sealed class PurgeSignInEventsHandler(IIdentityDbContext db, IPolicyProvider policies, TimeProvider timeProvider)
    : ICommandHandler<PurgeSignInEventsCommand, int>
{
    /// <summary>دفعات صغيرة: تقصير مدة الاحتفاظ دفعة واحدة لا يقفل الجدول على محاولات الدخول الجارية.</summary>
    private const int BatchSize = 5_000;

    public async Task<Result<int>> Handle(PurgeSignInEventsCommand command, CancellationToken cancellationToken)
    {
        var months = await policies.GetIntAsync(PolicyKeys.SignInEventsRetentionMonths, 12, cancellationToken);
        var cutoff = timeProvider.GetUtcNow().UtcDateTime.AddMonths(-months);

        // حذف مباشر في القاعدة دون تحميل: نسخة كل محاولة باقية في سجل التدقيق (Ledger) منذ كتابتها
        int deleted = 0, batch;
        do
        {
            batch = await db.SignInEvents.Where(e => e.CreatedAtUtc < cutoff).Take(BatchSize).ExecuteDeleteAsync(cancellationToken);
            deleted += batch;
        }
        while (batch == BatchSize);

        return deleted;
    }
}
