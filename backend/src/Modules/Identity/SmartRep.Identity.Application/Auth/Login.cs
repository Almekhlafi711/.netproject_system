using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Domain;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.Users;
using SmartRep.SharedKernel.Policies;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// ============================================================================
// حالة الاستخدام UC-01: تسجيل الدخول (FR-34)
// التسلسل: التحقق من كلمة المرور مع قفل الحساب عند التكرار ← حالة الحساب ← الجهاز ← إصدار التوكنات.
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
        RuleFor(c => c.UserName).NotEmpty().WithMessage("اسم المستخدم مطلوب.").MaximumLength(256);
        RuleFor(c => c.Password).NotEmpty().WithMessage("كلمة المرور مطلوبة.").MaximumLength(128);
        RuleFor(c => c.DeviceId).NotEmpty().WithMessage("معرّف الجهاز مطلوب.").MaximumLength(100);
        RuleFor(c => c.Platform).NotEmpty().Must(p => p is "web" or "android" or "ios")
            .WithMessage("المنصة يجب أن تكون web أو android أو ios.");
        RuleFor(c => c.DeviceName).MaximumLength(150);
    }
}

internal sealed class LoginHandler(
    UserManager<AppUser> userManager,
    IIdentityDbContext db,
    TokenIssuer tokenIssuer,
    IPolicyProvider policies,
    TimeProvider timeProvider) : ICommandHandler<LoginCommand, AuthResult>
{
    public async Task<Result<AuthResult>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(command.UserName.Trim());
        if (user is null)
        {
            // نُجري عملية تجزئة وهمية حتى يستغرق الرد نفس الوقت تقريباً سواء وُجد المستخدم أم لا،
            // فلا يستطيع المهاجم معرفة الأسماء الموجودة من فرق زمن الاستجابة (Timing attack)
            userManager.PasswordHasher.HashPassword(new AppUser(), command.Password);
            return IdentityErrors.InvalidCredentials;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return IdentityErrors.LockedOut;
        }

        if (!await userManager.CheckPasswordAsync(user, command.Password))
        {
            // كل محاولة فاشلة تُحتسب، وعند بلوغ الحد يُقفل الحساب تلقائياً لمدة محددة (حماية من التخمين)
            await userManager.AccessFailedAsync(user);
            return await userManager.IsLockedOutAsync(user) ? IdentityErrors.LockedOut : IdentityErrors.InvalidCredentials;
        }

        // حالة الحساب نفحصها بعد كلمة المرور، حتى لا نكشف لمن لا يعرفها أن الحساب موجود وموقوف
        if (!user.IsActive)
        {
            return IdentityErrors.AccountDisabled;
        }

        var deviceCheck = await CheckDeviceAsync(user, command, cancellationToken);
        if (deviceCheck.IsFailure)
        {
            return deviceCheck.Error;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        user.LastLoginAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        // كل دخول جديد يبدأ «عائلة» توكنات جديدة (انظر RefreshToken لشرح كشف إعادة الاستخدام)
        var (result, _) = await tokenIssuer.IssueAsync(user, command.DeviceId, SequentialGuid.New(), command.IpAddress, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task<Result> CheckDeviceAsync(AppUser user, LoginCommand command, CancellationToken cancellationToken)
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
                return Result.Failure(IdentityErrors.DevicePendingApproval);
            }

            return Result.Success();
        }

        if (device.IsBlocked)
        {
            return Result.Failure(IdentityErrors.DeviceBlocked);
        }

        if (requiresApproval && !device.IsApproved)
        {
            return Result.Failure(IdentityErrors.DevicePendingApproval);
        }

        device.LastSeenUtc = now;
        device.DeviceName = command.DeviceName ?? device.DeviceName;
        return Result.Success();
    }
}
