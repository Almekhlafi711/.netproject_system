using SmartRep.CompanySimulator.Contract;

namespace SmartRep.CompanySimulator.Systems.Sales;

/// <summary>مندوب مبيعات بصيغة العقد v1: رمزه الذي تُنسب إليه الفواتير، وفرعه برمزه.</summary>
public sealed record SalespersonDto(string ExternalId, string Code, string Name, string BranchCode, string? Phone, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>تعديل يجريه موظفو الشركة على مندوب في الـ ERP (نقل بين الفروع، إيقاف، إضافة).</summary>
public sealed record SalespersonChange(string? Name, string? BranchCode, bool? IsActive);

/// <summary>
/// بيانات مجال المبيعات في الـ ERP المحاكي (ADR-0007، الوحدة 2): مندوبو المبيعات. أربعة في صنعاء (يقابلون حسابات العرض)،
/// وواحد في عدن بلا حساب بعد. في الذاكرة، وكل تعديل يرفع وقت تعديل السجل فيصل في المزامنة التالية.
/// </summary>
public sealed class SalesStore
{
    private static readonly DateTime Origin = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Lock _gate = new();
    private readonly List<SalespersonDto> _salespersons =
    [
        new("101", "S-01", "أحمد الشامي", "HQ", "+967-770-100001", true, Origin.AddMinutes(10)),
        new("102", "S-02", "خالد العنسي", "HQ", "+967-770-100002", true, Origin.AddMinutes(11)),
        new("103", "S-03", "سالم الحداد", "HQ", "+967-770-100003", true, Origin.AddMinutes(12)),
        new("104", "S-04", "ياسر المقطري", "HQ", "+967-770-100004", true, Origin.AddMinutes(13)),
        new("105", "S-05", "عبدالله باوزير", "ADN", "+967-770-100005", true, Origin.AddMinutes(14)),
    ];

    private DateTime _lastModified = Origin.AddMinutes(14);

    public IReadOnlyList<SalespersonDto> Salespersons
    {
        get
        {
            lock (_gate)
            {
                return [.. _salespersons];
            }
        }
    }

    /// <summary>يعدّل مندوباً برمزه أو يضيفه (الإضافة تحتاج الاسم والفرع)؛ يعيد السجل أو null.</summary>
    public SalespersonDto? Change(string code, SalespersonChange change)
    {
        lock (_gate)
        {
            var index = _salespersons.FindIndex(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                if (change.Name is null || change.BranchCode is null)
                {
                    return null;
                }

                var created = new SalespersonDto(
                    (101 + _salespersons.Count).ToString(System.Globalization.CultureInfo.InvariantCulture), code.ToUpperInvariant(),
                    change.Name, change.BranchCode, null, change.IsActive ?? true, NextModified());
                _salespersons.Add(created);
                return created;
            }

            var current = _salespersons[index];
            var updated = current with
            {
                Name = change.Name ?? current.Name,
                BranchCode = change.BranchCode ?? current.BranchCode,
                IsActive = change.IsActive ?? current.IsActive,
                ModifiedAtUtc = NextModified(),
            };
            _salespersons[index] = updated;
            return updated;
        }
    }

    private DateTime NextModified()
    {
        var now = DateTime.UtcNow;
        _lastModified = now > _lastModified ? now : _lastModified.AddMilliseconds(1);
        return _lastModified;
    }
}

/// <summary>مسار مجال المبيعات: <c>/sales/v1/salespersons</c> بترقيم «ما تغيّر»، ومسار محاكاة تعديله.</summary>
public static class SalesArea
{
    public static void Map(RouteGroupBuilder sales, RouteGroupBuilder control)
    {
        sales.MapGet("salespersons", (DateTime? changedSince, string? cursor, int? limit, SalesStore store) =>
                Results.Ok(ChangeFeed.Page(store.Salespersons, s => s.ModifiedAtUtc, s => s.ExternalId, changedSince, cursor, limit)))
            .WithSummary("مندوبو المبيعات برموزهم وفروعهم");

        control.MapPut("sales/salespersons/{code}", (string code, SalespersonChange change, SalesStore store) =>
                store.Change(code, change) is { } salesperson ? Results.Ok(salesperson) : Results.NotFound())
            .WithSummary("محاكاة تعديل مندوب في الـ ERP أو إضافته (نقل بين الفروع، إيقاف)");
    }
}
