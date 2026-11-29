using Microsoft.AspNetCore.Identity;

namespace SmartRep.Identity.Infrastructure.Authentication;

/// <summary>
/// رسائل أخطاء نظام الهوية بالعربية (NFR-14: الواجهات عربية وتعرض سبب الرفض).
/// نترجم الرسائل التي تظهر فعلاً للمستخدمين، والبقية تبقى بالرسالة الافتراضية.
/// </summary>
internal sealed class ArabicIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"كلمة المرور يجب ألا تقل عن {length} أحرف." };

    public override IdentityError PasswordRequiresDigit() =>
        new() { Code = nameof(PasswordRequiresDigit), Description = "كلمة المرور يجب أن تحتوي رقماً واحداً على الأقل." };

    public override IdentityError PasswordRequiresLower() =>
        new() { Code = nameof(PasswordRequiresLower), Description = "كلمة المرور يجب أن تحتوي حرفاً لاتينياً صغيراً على الأقل." };

    public override IdentityError PasswordRequiresUpper() =>
        new() { Code = nameof(PasswordRequiresUpper), Description = "كلمة المرور يجب أن تحتوي حرفاً لاتينياً كبيراً على الأقل." };

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "كلمة المرور يجب أن تحتوي رمزاً خاصاً على الأقل." };

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"كلمة المرور يجب أن تحتوي {uniqueChars} أحرف مختلفة على الأقل." };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = "كلمة المرور الحالية غير صحيحة." };

    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = $"اسم المستخدم «{userName}» مستخدم مسبقاً." };

    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = $"اسم المستخدم «{userName}» غير صالح." };

    public override IdentityError InvalidToken() =>
        new() { Code = nameof(InvalidToken), Description = "الرمز غير صالح أو منتهي الصلاحية." };
}
