using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;

namespace SmartRep.CompanySimulator.Contract;

/// <summary>صفحة تغييرات بصيغة العقد: <c>{ "items": [...], "nextCursor": "..." | null }</c>.</summary>
public sealed record ChangePage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>
/// ترقيم «ما تغيّر» كما يلزمه عقد التكامل v1: السجلات مرتبة تصاعدياً بوقت التعديل ثم بالمعرّف، والمؤشر يحمل آخر
/// (وقت، معرّف) أُرسل، فالصفحة التالية تبدأ بعده بالضبط: لا يتكرر سجل ولا يُتخطى حتى لو تشارك سجلان الوقت نفسه.
/// </summary>
public static class ChangeFeed
{
    public const int DefaultLimit = 500;
    public const int MaxLimit = 1000;

    public static ChangePage<T> Page<T>(
        IEnumerable<T> source, Func<T, DateTime> modifiedAt, Func<T, string> id, DateTime? changedSince, string? cursor, int? limit)
    {
        var size = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var query = source.Where(r => changedSince is null || modifiedAt(r) > changedSince.Value);

        if (Decode(cursor) is { } after)
        {
            query = query.Where(r => modifiedAt(r) > after.At
                                     || (modifiedAt(r) == after.At && string.CompareOrdinal(id(r), after.Id) > 0));
        }

        var page = query.OrderBy(modifiedAt).ThenBy(id, StringComparer.Ordinal).Take(size + 1).ToList();
        var hasMore = page.Count > size;
        var items = hasMore ? page[..size] : page;
        var next = hasMore ? Encode(modifiedAt(items[^1]), id(items[^1])) : null;
        return new ChangePage<T>(items, next);
    }

    private static string Encode(DateTime at, string id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{at.Ticks.ToString(CultureInfo.InvariantCulture)}|{id}"));

    private static (DateTime At, string Id)? Decode(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('|', 2);
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
        {
            throw new FormatException("مؤشر غير صالح.");
        }

        return (new DateTime(ticks, DateTimeKind.Utc), parts[1]);
    }

    /// <summary>
    /// رد الجلب بصيغة العقد: الصفحة، أو 400 بصيغة ProblemDetails لمؤشر لم يصدر عن هذا المورد. النوع المعلن يجعل نموذج
    /// السجل جزءاً من العقد المنشور.
    /// </summary>
    public static Results<Ok<ChangePage<T>>, ProblemHttpResult> Respond<T>(
        IEnumerable<T> source, Func<T, DateTime> modifiedAt, Func<T, string> id, DateTime? changedSince, string? cursor, int? limit)
    {
        try
        {
            return TypedResults.Ok(Page(source, modifiedAt, id, changedSince, cursor, limit));
        }
        catch (FormatException)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "مؤشر غير صالح",
                detail: "استخدم nextCursor كما أعادته الصفحة السابقة، أو اترك cursor فارغاً للبدء من أول السجلات.");
        }
    }
}
