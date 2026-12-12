namespace SmartRep.CompanySimulator.Systems.Accounting;

/// <summary>
/// ذمم العملاء في مجال المحاسبة (F7.5، D7.3): رصيد لكل عميل بمعرّفه في مجال العملاء، ووقت آخر تغيّر. العميل بلا سطر لا ذمة
/// عليه (رصيده صفر). الاستعلام اللحظي يعيد الرصيد «حتى الآن»، والمسار التزايدي يعيد ما تغيّر.
/// </summary>
public sealed class ReceivablesStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private DateTime _lastModified = DateTime.MinValue;

    public IReadOnlyList<ReceivableDto> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries.Select(e => new ReceivableDto(e.Key, e.Value.Balance, e.Value.ModifiedAtUtc, true, e.Value.ModifiedAtUtc))];
            }
        }
    }

    /// <summary>الرصيد الآن، أو null إن كان الاستعلام عن هذا العميل معطّلاً.</summary>
    public CustomerBalanceDto? Live(string customerExternalId)
    {
        lock (_gate)
        {
            var found = _entries.TryGetValue(customerExternalId, out var entry);
            return found && entry!.Unavailable ? null : new CustomerBalanceDto(customerExternalId, found ? entry!.Balance : 0, DateTime.UtcNow);
        }
    }

    public ReceivableDto Change(string customerExternalId, ReceivableChange change)
    {
        lock (_gate)
        {
            var current = _entries.GetValueOrDefault(customerExternalId) ?? new Entry(0, false, DateTime.MinValue);
            var balance = change.Balance ?? current.Balance;
            var modified = balance != current.Balance || current.ModifiedAtUtc == DateTime.MinValue ? NextModified() : current.ModifiedAtUtc;
            var updated = new Entry(balance, change.Unavailable ?? current.Unavailable, modified);
            _entries[customerExternalId] = updated;
            return new ReceivableDto(customerExternalId, updated.Balance, updated.ModifiedAtUtc, true, updated.ModifiedAtUtc);
        }
    }

    // وقت تعديل متزايد دائماً، كما يضمنه نظام حقيقي بساعته
    private DateTime NextModified()
    {
        var now = DateTime.UtcNow;
        _lastModified = now > _lastModified ? now : _lastModified.AddMilliseconds(1);
        return _lastModified;
    }

    private sealed record Entry(decimal Balance, bool Unavailable, DateTime ModifiedAtUtc);
}
