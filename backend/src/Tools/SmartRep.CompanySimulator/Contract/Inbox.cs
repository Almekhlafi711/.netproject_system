using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace SmartRep.CompanySimulator.Contract;

/// <summary>رد قبول مستند بصيغة العقد: <c>{ "reference": "...", "duplicate": true|false }</c>.</summary>
public sealed record SendResponse(string Reference, bool Duplicate);

/// <summary>
/// صندوق الوارد في المحاكي: كل مستند يصل بمفتاح منع التكرار (<c>Idempotency-Key</c>) يُحفظ مرة واحدة ويُعطى مرجعاً؛
/// وصوله ثانيةً بالمفتاح نفسه يعيد المرجع نفسه دون قيد جديد، كما يجب أن يفعل نظام الشركة الحقيقي.
/// </summary>
public sealed class Inbox
{
    private readonly ConcurrentDictionary<string, string> _references = new(StringComparer.Ordinal);
    private int _sequence;

    /// <summary>المستندات المستلمة بحمولتها، لفحصها في الاختبار والعرض.</summary>
    public ConcurrentDictionary<string, JsonElement> Documents { get; } = new(StringComparer.Ordinal);

    public SendResponse Receive(string system, string path, string idempotencyKey, JsonElement payload, string referencePrefix)
    {
        var key = $"{system}/{path}/{idempotencyKey}";
        var created = false;
        var reference = _references.GetOrAdd(key, _ =>
        {
            created = true;
            var number = Interlocked.Increment(ref _sequence);
            return $"{referencePrefix}-{DateTime.UtcNow:yyyyMMdd}-{number.ToString("D6", CultureInfo.InvariantCulture)}";
        });

        if (created)
        {
            Documents[key] = payload.Clone();
        }

        return new SendResponse(reference, !created);
    }
}
