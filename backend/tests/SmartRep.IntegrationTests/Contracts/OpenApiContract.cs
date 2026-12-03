using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartRep.IntegrationTests.Contracts;

/// <summary>
/// عقد الـ API المحفوظ (F0.3): وصف OpenAPI كما يولّده الخادم نفسه، محفوظاً في <c>docs/api/openapi.json</c>. منه تُولَّد
/// أنواع الواجهات ودوالها دون تشغيل الخادم (F0.6)، ويقارنه اختبار بالكود في كل تشغيل: أي تغيير في نقطة أو نموذج يُفشل
/// الاختبار حتى يُعاد التوليد، فلا يتغير ما تعتمد عليه الواجهات بصمت. والفرق في الملف هو «أثر على الواجهة» للسبرنت.
/// </summary>
public static class OpenApiContract
{
    public const string RelativePath = "docs/api/openapi.json";

    /// <summary>المستند الذي يُحفظ: الإصدار الأول. إصدار جديد (v2) يُضاف ملفاً بجانبه.</summary>
    public const string DocumentUrl = "/openapi/v1.json";

    /// <summary>متغير البيئة الذي يعيد توليد الملف بعد مراجعة التغيير.</summary>
    public const string UpdateVariable = "SMARTREP_UPDATE_OPENAPI";

    private static readonly string[] HttpMethods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,

        // العربية في الأوصاف ورسائل الأخطاء تبقى مقروءة في الملف وفي فروقه، لا ا...
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// يثبّت المستند ليتطابق بين الأجهزة: يحذف <c>servers</c> (عنوان الطلب الذي ولّده، يختلف بين الاختبار والتشغيل)،
    /// وتنسيق واحد بنهاية سطر LF وسطر أخير فارغ.
    /// </summary>
    public static string Normalize(string document)
    {
        var root = JsonNode.Parse(document)?.AsObject() ?? throw new InvalidOperationException("مستند OpenAPI فارغ.");
        root.Remove("servers");
        return root.ToJsonString(WriteOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    /// <summary>
    /// «أثر على الواجهة» بين نسختين من العقد: العمليات (الطريقة والمسار) والنماذج المضافة والمحذوفة والمعدّلة،
    /// وأي فرق آخر في المستند. قائمة فارغة = لا فرق. <paramref name="consumers"/> من يكسره الحذف: الواجهات لعقد
    /// الـ API، والأنظمة المرتبطة لعقد التكامل (F0.7).
    /// </summary>
    public static IReadOnlyList<string> Impact(string approved, string generated, string consumers = "الواجهات")
    {
        var before = JsonNode.Parse(approved)?.AsObject() ?? [];
        var after = JsonNode.Parse(generated)?.AsObject() ?? [];
        var lines = new List<string>();

        AppendSection(lines, "نقاط الـ API", Operations(before), Operations(after), consumers);
        AppendSection(lines, "النماذج", Schemas(before), Schemas(after), consumers);

        var otherKeys = before.Select(p => p.Key).Union(after.Select(p => p.Key), StringComparer.Ordinal)
            .Where(k => k is not "paths" and not "components")
            .Concat(ComponentKeys(before).Union(ComponentKeys(after), StringComparer.Ordinal).Select(k => "components." + k));
        var other = otherKeys.Where(k => !JsonNode.DeepEquals(Locate(before, k), Locate(after, k))).Order(StringComparer.Ordinal).ToList();
        if (other.Count > 0)
        {
            lines.Add("أجزاء أخرى من المستند: " + string.Join("، ", other));
        }

        return lines;
    }

    private static void AppendSection(
        List<string> lines, string title, Dictionary<string, JsonNode?> before, Dictionary<string, JsonNode?> after, string consumers)
    {
        var added = after.Keys.Where(k => !before.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
        var removed = before.Keys.Where(k => !after.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
        var changed = before.Keys.Where(k => after.TryGetValue(k, out var node) && !JsonNode.DeepEquals(before[k], node)).Order(StringComparer.Ordinal).ToList();

        Append(lines, $"{title} المضافة", added);
        Append(lines, $"{title} المحذوفة (تكسر ما يستخدمها في {consumers})", removed);
        Append(lines, $"{title} المعدّلة", changed);
    }

    private static void Append(List<string> lines, string heading, List<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{heading} ({items.Count}):"));
        lines.AddRange(items.Select(i => "  - " + i));
    }

    private static Dictionary<string, JsonNode?> Operations(JsonObject document)
    {
        var operations = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        if (document["paths"] is not JsonObject paths)
        {
            return operations;
        }

        foreach (var (path, item) in paths)
        {
            if (item is not JsonObject pathItem)
            {
                continue;
            }

            // معاملات مشتركة على مستوى المسار تُحسب ضمن كل عملية فيه
            var shared = pathItem.Where(p => !HttpMethods.Contains(p.Key)).ToList();
            foreach (var method in HttpMethods.Where(pathItem.ContainsKey))
            {
                var operation = new JsonObject
                {
                    ["operation"] = pathItem[method]?.DeepClone(),
                    ["shared"] = new JsonObject(shared.Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone()))),
                };
                operations[$"{method.ToUpperInvariant()} {path}"] = operation;
            }
        }

        return operations;
    }

    private static Dictionary<string, JsonNode?> Schemas(JsonObject document) =>
        document["components"]?["schemas"] is JsonObject schemas
            ? schemas.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)
            : new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

    private static IEnumerable<string> ComponentKeys(JsonObject document) =>
        document["components"] is JsonObject components ? components.Select(p => p.Key).Where(k => k != "schemas") : [];

    private static JsonNode? Locate(JsonObject document, string key) =>
        key.StartsWith("components.", StringComparison.Ordinal) ? document["components"]?[key["components.".Length..]] : document[key];

    /// <summary>نص الفرق للعرض في رسالة الفشل.</summary>
    public static string Describe(IReadOnlyList<string> impact)
    {
        var text = new StringBuilder();
        foreach (var line in impact)
        {
            text.AppendLine(line);
        }

        return text.ToString();
    }
}
