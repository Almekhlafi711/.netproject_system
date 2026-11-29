using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// ============================================================================
// الدخول السريع لحسابات العرض (بيئة التطوير والعرض فقط).
// لا تُسجَّل هذه المسارات أصلاً إلا في بيئة Development مع Demo:QuickLogin = true (انظر AuthEndpoints)،
// فلا وجود لها في الإنتاج. كلمة المرور لا تصل للواجهة إطلاقاً: الخادم يصدر الجلسة مباشرة لاسم المستخدم المختار.
// ============================================================================

/// <summary>حساب يظهر في لوحة الدخول السريع.</summary>
public sealed record DemoAccount(string UserName, string FullName, string Role, string RoleName, int ScopeLevel);

public sealed record GetDemoAccountsQuery : IQuery<IReadOnlyList<DemoAccount>>;

internal sealed class GetDemoAccountsHandler(IIdentityDbContext db) : IQueryHandler<GetDemoAccountsQuery, IReadOnlyList<DemoAccount>>
{
    public async Task<Result<IReadOnlyList<DemoAccount>>> Handle(GetDemoAccountsQuery query, CancellationToken cancellationToken)
    {
        var rows = await (from u in db.Users.AsNoTracking()
                          join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                          join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                          where u.IsActive
                          select new DemoAccount(u.UserName!, u.FullName, r.Name!, r.ArabicName, u.ScopeLevel))
            .ToListAsync(cancellationToken);
        return rows.GroupBy(a => a.UserName).Select(g => g.First()).OrderBy(a => a.UserName, StringComparer.Ordinal).ToList();
    }
}

public sealed record DemoLoginCommand(string UserName, string DeviceId, string? DeviceName, string? IpAddress) : ICommand<AuthResult>;

internal sealed class DemoLoginValidator : AbstractValidator<DemoLoginCommand>
{
    public DemoLoginValidator()
    {
        RuleFor(c => c.UserName).NotEmpty().MaximumLength(100);
        RuleFor(c => c.DeviceId).NotEmpty().WithMessage("معرّف الجهاز مطلوب.").MaximumLength(100);
    }
}

internal sealed class DemoLoginHandler(
    UserManager<AppUser> userManager, IIdentityDbContext db, TokenIssuer tokenIssuer, TimeProvider timeProvider) : ICommandHandler<DemoLoginCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(DemoLoginCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(command.UserName.Trim());
        if (user is null)
        {
            return IdentityErrors.InvalidCredentials;
        }

        // نفس قيود الدخول العادي على الحساب: موقوف أو مقفول لا يدخل حتى في العرض
        if (!user.IsActive)
        {
            return IdentityErrors.AccountDisabled;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return IdentityErrors.LockedOut;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var device = await db.UserDevices.FirstOrDefaultAsync(d => d.UserId == user.Id && d.DeviceId == command.DeviceId, cancellationToken);
        if (device is null)
        {
            db.UserDevices.Add(new UserDevice
            {
                Id = SequentialGuid.New(),
                UserId = user.Id,
                DeviceId = command.DeviceId,
                DeviceName = command.DeviceName,
                Platform = "web",
                IsApproved = true,
                FirstSeenUtc = now,
                LastSeenUtc = now,
            });
        }
        else
        {
            device.LastSeenUtc = now;
        }

        user.LastLoginAtUtc = now;
        var (result, _) = await tokenIssuer.IssueAsync(user, command.DeviceId, SequentialGuid.New(), command.IpAddress, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }
}
