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
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _references = new(StringComparer.Ordinal);
    private int _sequence;

    /// <summary>المستندات المستلمة بحمولتها، لفحصها في الاختبار والعرض.</summary>
    public ConcurrentDictionary<string, JsonElement> Documents { get; } = new(StringComparer.Ordinal);

    /// <remarks>الفحص والقيد تحت قفل واحد: طلبان متزامنان بالمفتاح نفسه يأخذان المرجع نفسه، وواحد منهما فقط «جديد».</remarks>
    public SendResponse Receive(string system, string path, string idempotencyKey, JsonElement payload, string referencePrefix)
    {
        var key = $"{system}/{path}/{idempotencyKey}";
        lock (_gate)
        {
            if (_references.TryGetValue(key, out var existing))
            {
                return new SendResponse(existing, Duplicate: true);
            }

            var reference = $"{referencePrefix}-{DateTime.UtcNow:yyyyMMdd}-{(++_sequence).ToString("D6", CultureInfo.InvariantCulture)}";
            _references[key] = reference;
            Documents[key] = payload.Clone();
            return new SendResponse(reference, Duplicate: false);
        }
    }
}
