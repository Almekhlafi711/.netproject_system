using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Identity.Application.Access;

// الصلاحيات الإضافية (ADR-0006): صلاحيات الوظيفة الأساسية ثابتة بالكود، وما يحتاجه موظف بعينه فوقها يمنحه له
// مسؤول النظام أو المدير العام بسبب ومدة اختيارية، ويسحبه أيٌّ منهما. المنح والسحب يسريان فوراً: بصمة أمان جديدة
// تُبطل توكنات الموظف الحالية، وإشارة لحظية لمتصفحه فيجدد جلسته وتتحدث قوائمه دون إعادة دخول.

/// <summary>صلاحية إضافية كما تُعرض: من مُنحها، وماذا، ولماذا، ومن منحها، وحالتها الآن.</summary>
public sealed record PermissionGrantItem(
    Guid Id,
    Guid UserId,
    string UserName,
    string FullName,
    string Permission,
    string PermissionName,
    string Reason,
    Guid GrantedById,
    string GrantedByName,
    DateTime GrantedAtUtc,
    DateTime? ExpiresAtUtc,
    string Status,
    DateTime? EndedAtUtc,
    string? RevokedByName,
    string? RevokeReason);

/// <summary>
/// صلاحيات موظف مفصّلة: الأساسية من وظيفته، والإضافية السارية، والفعلية (اتحادهما)،
/// وما يجوز للمستخدم الحالي أن يمنحه له الآن (بعد القيود كلها).
/// </summary>
public sealed record UserPermissionsResponse(
    Guid UserId,
    string UserName,
    string FullName,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Basic,
    IReadOnlyList<PermissionGrantItem> Additional,
    IReadOnlyList<string> Effective,
    IReadOnlyList<string> Grantable);

internal static class PermissionNames
{
    private static readonly Dictionary<string, string> Names = Permissions.All.ToDictionary(p => p.Code, p => p.ArabicName, StringComparer.Ordinal);

    public static string Of(string code) => Names.GetValueOrDefault(code, code);
}
