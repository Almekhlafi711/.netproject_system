namespace SmartRep.CompanySimulator.Contract;

/// <summary>
/// سجلات مورد واحد في الذاكرة كما يحفظها نظام حقيقي: كل تعديل أو إضافة يأخذ وقت تعديل متزايداً لا يتساوى فيه تعديلان،
/// فيصل في المزامنة التالية. السجل يُعرف بمفتاحه (الرمز)، وآمن للاستدعاء المتوازي.
/// </summary>
public sealed class RecordStore<T>(IEnumerable<T> seed, Func<T, string> key, DateTime lastSeeded)
    where T : class
{
    private readonly Lock _gate = new();
    private readonly List<T> _items = [.. seed];
    private DateTime _lastModified = lastSeeded;

    public IReadOnlyList<T> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    public T? Find(string code)
    {
        lock (_gate)
        {
            return _items.Find(i => Matches(i, code));
        }
    }

    /// <summary>يعدّل السجل ذا الرمز بوقت تعديل جديد؛ null إن لم يوجد.</summary>
    public T? Change(string code, Func<T, DateTime, T> change)
    {
        lock (_gate)
        {
            var index = _items.FindIndex(i => Matches(i, code));
            if (index < 0)
            {
                return null;
            }

            _items[index] = change(_items[index], NextModified());
            return _items[index];
        }
    }

    /// <summary>
    /// السجل الذي يحقق الشرط إن وُجد، وإلا يضيف ما تبنيه <paramref name="create"/> من رقمه التسلسلي ووقت تعديله. الفحص
    /// والإضافة تحت قفل واحد، فطلبان متزامنان لا ينشئان سجلين.
    /// </summary>
    public (T Item, bool Created) FindOrAdd(Func<T, bool> existing, Func<int, DateTime, T> create)
    {
        lock (_gate)
        {
            if (_items.Find(i => existing(i)) is { } found)
            {
                return (found, false);
            }

            var item = create(_items.Count + 1, NextModified());
            _items.Add(item);
            return (item, true);
        }
    }

    /// <summary>
    /// يعدّل السجل ذا الرمز، أو يضيف ما تبنيه <paramref name="create"/> إن لم يوجد (موظف الشركة يضيف فئة أو صنفاً أو قائمة)،
    /// تحت قفل واحد.
    /// </summary>
    public T ChangeOrAdd(string code, Func<T, DateTime, T> change, Func<int, DateTime, T> create)
    {
        lock (_gate)
        {
            var index = _items.FindIndex(i => Matches(i, code));
            if (index >= 0)
            {
                _items[index] = change(_items[index], NextModified());
                return _items[index];
            }

            var item = create(_items.Count + 1, NextModified());
            _items.Add(item);
            return item;
        }
    }

    private bool Matches(T item, string code) => string.Equals(key(item), code, StringComparison.OrdinalIgnoreCase);

    private DateTime NextModified()
    {
        var now = DateTime.UtcNow;
        _lastModified = now > _lastModified ? now : _lastModified.AddMilliseconds(1);
        return _lastModified;
    }
}
