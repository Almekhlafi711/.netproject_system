namespace SmartRep.Application.Abstractions.Security;

/// <summary>
/// المستخدم الذي ينفّذ الطلب الحالي. طبقة التطبيق تعتمد على هذه الواجهة فقط،
/// ولا تعرف من أين جاءت البيانات (توكن JWT، أو مهمة خلفية، أو اختبار).
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>معرّف المستخدم. يرمي استثناءً إذا لم يكن هناك مستخدم مصادق.</summary>
    Guid UserId { get; }

    string? UserName { get; }

    /// <summary>الاسم الكامل للعرض؛ يرجع لاسم الدخول إن لم يتوفر.</summary>
    string? FullName { get; }

    DataScope Scope { get; }

    /// <summary>الجهاز الذي صدر له توكن الطلب الحالي؛ null لطلب بلا مستخدم (عميل خارجي أو مهمة خلفية).</summary>
    string? DeviceId { get; }

    IReadOnlyCollection<string> Roles { get; }

    bool HasPermission(string permission);
}
