using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Application.Auth;

// الخروج: إبطال عائلة توكن التجديد كاملة (كل التوكنات الناتجة عن هذا الدخول).

public sealed record LogoutCommand(string RefreshToken) : ICommand;

internal sealed class LogoutHandler(IIdentityDbContext db, ITokenService tokenService, TimeProvider timeProvider)
    : ICommandHandler<LogoutCommand>
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        var hash = tokenService.HashToken(command.RefreshToken);
        var token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        // الخروج ينجح دائماً حتى لو كان التوكن غير معروف: لا نكشف أي معلومة عن صلاحية التوكنات
        if (token is null)
        {
            return Result.Success();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var family = await db.RefreshTokens
            .Where(t => t.FamilyId == token.FamilyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var t in family)
        {
            t.Revoke(now, "logout");
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// بيانات المستخدم الحالي: تستدعيها الواجهات عند فتح التطبيق لبناء القوائم حسب الصلاحيات.
