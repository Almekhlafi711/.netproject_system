namespace SmartRep.Application.Abstractions.Policies;

/// <summary>
/// قراءة السياسات القابلة للتهيئة (FR-40) من أي وحدة دون معرفة مكان تخزينها.
/// التنفيذ في وحدة الحوكمة مع تخزين مؤقت (Cache)، لأن بعض السياسات تُقرأ مع كل طلب
/// (مثل مدة الجلسة)، ولا نريد استعلام القاعدة في كل مرة.
/// </summary>
public interface IPolicyProvider
{
    Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken = default);

    Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken cancellationToken = default);

    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default);

    /// <summary>
    /// قيمة السياسة مع وقت آخر تعديل لها (إصدارها)، لمن يحفظ مع قراره السياسات التي بُني عليها (D5.4). ModifiedAtUtc
    /// فارغ إن لم تُعدَّل منذ الزرع أو لم تُزرع.
    /// </summary>
    Task<PolicyReading> ReadAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>سياسة كما قُرئت: قيمتها النصية (فارغة إن لم تُزرع) ووقت آخر تعديل لها.</summary>
public sealed record PolicyReading(string Key, string? Value, DateTime? ModifiedAtUtc);
