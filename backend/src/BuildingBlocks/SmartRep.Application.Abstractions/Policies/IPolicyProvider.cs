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
}
