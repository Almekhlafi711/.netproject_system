namespace SmartRep.Identity.Domain.Users;

/// <summary>
/// صلاحية سبق أن عرفها النظام. يُستخدم لتمييز الصلاحية «الجديدة» (أُضيفت في إصدار أحدث من الكود)
/// عن صلاحية «سحبها المسؤول» عمداً من دور: الجديدة تُمنح تلقائياً لأدوارها الافتراضية مرة واحدة،
/// والمسحوبة لا تُعاد أبداً.
/// </summary>
public sealed class KnownPermission
{
    public required string Code { get; init; }

    /// <summary>وقت تسجيل الصلاحية لأول مرة (UTC).</summary>
    public DateTime AddedAtUtc { get; init; }
}
