using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Results;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Identity.Application.Auth;

// ============================================================================
// حالة الاستخدام UC-01: تسجيل الدخول (FR-34)
// التسلسل: التحقق من كلمة المرور مع قفل الحساب عند التكرار ← حالة الحساب ← الجهاز ← إصدار التوكنات.
// كل محاولة تُسجَّل بنتيجتها في سجل أحداث الدخول (F1.5) دون أن يتغير الرد على صاحبها.
// ============================================================================

public sealed record LoginCommand(
    string UserName,
    string Password,
    string DeviceId,
    string? DeviceName,
    string Platform,
    string? IpAddress) : ICommand<AuthResult>;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        // الأطوال نفسها التي يحفظ بها سجل أحداث الدخول المحاولة كما وصلت
        RuleFor(c => c.UserName).NotEmpty().WithMessage("اسم المستخدم مطلوب.").MaximumLength(SignInEvent.UserNameMaxLength);
        RuleFor(c => c.Password).NotEmpty().WithMessage("كلمة المرور مطلوبة.").MaximumLength(128);
        RuleFor(c => c.DeviceId).NotEmpty().WithMessage("معرّف الجهاز مطلوب.").MaximumLength(SignInEvent.DeviceIdMaxLength);
        RuleFor(c => c.Platform).NotEmpty().Must(p => p is "web" or "android" or "ios")
            .WithMessage("المنصة يجب أن تكون web أو android أو ios.");
        RuleFor(c => c.DeviceName).MaximumLength(150);
    }
}

internal sealed partial class LoginHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    TokenIssuer tokenIssuer,
    IPolicyProvider policies,
    TimeProvider timeProvider,
    ILogger<LoginHandler> logger) : ICommandHandler<LoginCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(command.UserName.Trim());
        if (user is null)
        {
            // نُجري عملية تجزئة وهمية حتى يستغرق الرد نفس الوقت تقريباً سواء وُجد المستخدم أم لا،
            // فلا يستطيع المهاجم معرفة الأسماء الموجودة من فرق زمن الاستجابة (Timing attack)
            userManager.PasswordHasher.HashPassword(new AppUser(), command.Password);
            return await RejectAsync(command, null, SignInOutcome.UnknownUser, cancellationToken);
        }

        if (await CheckAccountAsync(user, command, cancellationToken) is { } rejection)
        {
            return await RejectAsync(command, user, rejection, cancellationToken);
        }

        await userManager.ResetAccessFailedCountAsync(user);
        user.LastLoginAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        // كل دخول جديد يبدأ «عائلة» توكنات جديدة (انظر RefreshToken لشرح كشف إعادة الاستخدام)
        var (result, _) = await tokenIssuer.IssueAsync(user, command.DeviceId, SequentialGuid.New(), command.IpAddress, cancellationToken);

        // حدث الدخول الناجح يُحفظ مع توكن التجديد في الحفظ نفسه
        db.SignInEvents.Add(Event(command, user, SignInOutcome.Succeeded));
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>فحوص الحساب بالترتيب: القفل، ثم كلمة المرور، ثم الحالة، ثم الجهاز. يعيد نتيجة الرفض، أو null إن جاز الدخول.</summary>
    private async Task<SignInOutcome?> CheckAccountAsync(AppUser user, LoginCommand command, CancellationToken cancellationToken)
    {
        if (await userManager.IsLockedOutAsync(user))
        {
            return SignInOutcome.LockedOut;
        }

        if (!await userManager.CheckPasswordAsync(user, command.Password))
        {
            // كل محاولة فاشلة تُحتسب، وعند بلوغ الحد يُقفل الحساب تلقائياً لمدة محددة (حماية من التخمين)
            await userManager.AccessFailedAsync(user);
            return await userManager.IsLockedOutAsync(user) ? SignInOutcome.LockedOut : SignInOutcome.InvalidPassword;
        }

        // حالة الحساب نفحصها بعد كلمة المرور، حتى لا نكشف لمن لا يعرفها أن الحساب موجود وموقوف
        return user.IsActive ? await CheckDeviceAsync(user, command, cancellationToken) : SignInOutcome.AccountDisabled;
    }

    /// <summary>يسجّل المحاولة المرفوضة ويعيد خطأ نتيجتها. فشل التسجيل لا يغيّر الرد، ويُكتب في السجلات التقنية.</summary>
    private async Task<Result<AuthResult>> RejectAsync(
        LoginCommand command, AppUser? user, SignInOutcome outcome, CancellationToken cancellationToken)
    {
        var entry = db.SignInEvents.Add(Event(command, user, outcome));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            entry.State = EntityState.Detached;
            LogEventNotSaved(logger, ex, outcome);
        }

        return outcome switch
        {
            // الاسم غير الموجود وكلمة المرور الخاطئة بالرد نفسه، فلا يُعرف منه وجود الحساب
            SignInOutcome.UnknownUser or SignInOutcome.InvalidPassword => IdentityErrors.InvalidCredentials,
            SignInOutcome.LockedOut => IdentityErrors.LockedOut,
            SignInOutcome.AccountDisabled => IdentityErrors.AccountDisabled,
            SignInOutcome.DeviceBlocked => IdentityErrors.DeviceBlocked,
            SignInOutcome.DevicePendingApproval => IdentityErrors.DevicePendingApproval,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "ليست نتيجة رفض."),
        };
    }

    private static SignInEvent Event(LoginCommand command, AppUser? user, SignInOutcome outcome) =>
        SignInEvent.Record(command.UserName, user?.Id, user?.CompanyId, outcome, command.IpAddress, command.DeviceId, command.Platform);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in event ({Outcome}) could not be saved; the response was not affected.")]
    private static partial void LogEventNotSaved(ILogger logger, Exception exception, SignInOutcome outcome);

    /// <summary>الجهاز: يعيد نتيجة الرفض، أو null إن جاز الدخول منه.</summary>
    private async Task<SignInOutcome?> CheckDeviceAsync(AppUser user, LoginCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var device = await db.UserDevices
            .FirstOrDefaultAsync(d => d.UserId == user.Id && d.DeviceId == command.DeviceId, cancellationToken);

        // اعتماد الأجهزة يُطبَّق على الهواتف فقط (المتصفح ليس جهازاً ثابتاً يمكن اعتماده)
        var requiresApproval = command.Platform != "web"
                               && await policies.GetBoolAsync(PolicyKeys.RequireApprovedDevice, false, cancellationToken);

        if (device is null)
        {
            device = new UserDevice
            {
                Id = SequentialGuid.New(),
                UserId = user.Id,
                DeviceId = command.DeviceId,
                DeviceName = command.DeviceName,
                Platform = command.Platform,
                IsApproved = !requiresApproval,
                FirstSeenUtc = now,
                LastSeenUtc = now,
            };
            db.UserDevices.Add(device);

            if (requiresApproval)
            {
                // نحفظ الجهاز الجديد ليظهر للمسؤول في قائمة «بانتظار الاعتماد»
                await db.SaveChangesAsync(cancellationToken);
                return SignInOutcome.DevicePendingApproval;
            }

            return null;
        }

        if (device.IsBlocked)
        {
            return SignInOutcome.DeviceBlocked;
        }

        if (requiresApproval && !device.IsApproved)
        {
            return SignInOutcome.DevicePendingApproval;
        }

        device.LastSeenUtc = now;
        device.DeviceName = command.DeviceName ?? device.DeviceName;
        return null;
    }
}
