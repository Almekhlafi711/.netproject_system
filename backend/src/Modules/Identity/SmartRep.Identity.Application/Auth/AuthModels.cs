namespace SmartRep.Identity.Application.Auth;

/// <summary>نوع العميل: الويب يستلم توكن التجديد في Cookie آمنة، والهاتف يستلمه في جسم الرد ليحفظه في التخزين الآمن.</summary>
public enum ClientKind
{
    Web = 0,
    Mobile = 1,
}

/// <summary>بيانات المستخدم التي تحتاجها الواجهات بعد الدخول لبناء القوائم وإخفاء ما لا يحق له.</summary>
public sealed record UserProfile(
    Guid Id,
    string UserName,
    string FullName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string ScopeLevel,
    Guid? CompanyId,
    Guid? BranchId,
    Guid? TeamId,
    Guid? WarehouseId,
    bool MustChangePassword);

/// <summary>نتيجة الدخول أو التجديد.</summary>
public sealed record AuthResult(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserProfile User);
