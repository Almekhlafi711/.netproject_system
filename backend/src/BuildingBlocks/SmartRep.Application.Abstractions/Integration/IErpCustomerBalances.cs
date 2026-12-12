using SmartRep.Application.Abstractions.Integration.Contracts;

namespace SmartRep.Application.Abstractions.Integration;

/// <summary>
/// منفذ رصيد العميل في الـ ERP (F7.5، D7.3) لوحدة المبيعات: الاستعلام اللحظي بمهلة قصيرة، ووقت آخر سحب كامل ناجح لأرصدة
/// الشركة. تنفّذه وحدة التكامل؛ والمبيعات لا تعرف النظام ولا صيغته.
/// </summary>
public interface IErpCustomerBalances
{
    /// <summary>هل ضُبط نظام المحاسبة؟ غير المضبوط = لا ERP لهذه البيئة، والذمة المحلية وحدها هي الرصيد.</summary>
    bool IsConfigured { get; }

    /// <summary>الرصيد اللحظي، أو null إن تعذّر (انقطاع، مهلة، قاطع مفتوح، رد غير صالح). لا يرمي.</summary>
    Task<CustomerBalanceReading?> GetLiveAsync(string customerExternalId, CancellationToken cancellationToken);

    /// <summary>وقت آخر تشغيل ناجح لمسار أرصدة الذمم للشركة (يُسحب فيه كل ما تغيّر): الأرصدة المحفوظة مؤكدة حتى نحوه.</summary>
    Task<DateTime?> LastSyncedAtUtcAsync(Guid companyId, CancellationToken cancellationToken);
}
