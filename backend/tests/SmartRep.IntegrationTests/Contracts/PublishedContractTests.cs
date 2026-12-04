using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Conformance;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.IntegrationTests.Security;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.IntegrationTests.Contracts;

/// <summary>
/// عقد التكامل v1 المنشور (F0.7): ملف OpenAPI لكل مجال في <c>docs/integration/contract/v1</c>، هو ما يُعطى لأي جهة تربط
/// نظامها بالمنصة. الاختبار الأول يطابقه بالمحاكي (<c>/openapi/{system}.json</c>)، فلا يختلف المنشور عن السلوك الذي
/// تجتازه اختبارات التوافق. والثاني يتحقق أن كل حقل تقرؤه المنصة في كل مسار يصفه المنشور بنوعه، وأن ما لا تقبله فارغاً
/// يلزمه المنشور. والثالث لموارد الإرسال: كل حقل ترسله المنصة يصفه المنشور بنوعه، وما يلزمه المنشور ترسله دائماً.
/// </summary>
public sealed class PublishedContractTests(CompanySimulatorFactory simulator) : IClassFixture<CompanySimulatorFactory>
{
    public const string Folder = "docs/integration/contract/v1";

    public static TheoryData<string> Systems => new(SourceSystems.All);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Systems))]
    public async Task PublishedContract_MatchesTheSimulator(string system)
    {
        var generated = OpenApiContract.Normalize(await simulator.CreateClient().GetStringAsync($"/openapi/{system}.json", Cancellation));
        var path = PublishedPath(system);

        if (Environment.GetEnvironmentVariable(OpenApiContract.UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, generated, Cancellation);
            return;
        }

        Assert.True(File.Exists(path), $"العقد المنشور غير موجود: {path}. ولّده بتشغيل الاختبارات مع {OpenApiContract.UpdateVariable}=1.");
        var approved = (await File.ReadAllTextAsync(path, Cancellation)).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (approved == generated)
        {
            return;
        }

        var candidate = Path.Combine(Path.GetTempPath(), $"integration-contract-{system}.generated.json");
        await File.WriteAllTextAsync(candidate, generated, Cancellation);
        var impact = OpenApiContract.Impact(approved, generated, consumers: "الأنظمة المرتبطة");
        Assert.Fail(
            $"تغيّر عقد التكامل لمجال {system} عن المنشور في {Folder}/{system}.json. الأثر على من يربط معنا:\n" +
            (impact.Count > 0 ? OpenApiContract.Describe(impact) : "تنسيق الملف فقط (لا فرق في المحتوى).\n") +
            $"النسخة المولَّدة: {candidate}. إن كان التغيير مقصوداً أعد التوليد بـ {OpenApiContract.UpdateVariable}=1. الإضافة " +
            "مقبولة على v1؛ أما الحذف أو تغيير النوع فيكسر الأنظمة المرتبطة: يُضاف v2 بجانبه.");
    }

    [Theory]
    [MemberData(nameof(ConformanceFeeds.All), MemberType = typeof(ConformanceFeeds))]
    public async Task EveryFieldThePlatformReads_IsPublished(string feedName)
    {
        var feed = SyncFeedCatalog.Contract.Single(f => f.Name == feedName);
        var document = JsonNode.Parse(await File.ReadAllTextAsync(PublishedPath(feed.SourceSystem), Cancellation))!.AsObject();
        var route = $"/{feed.SourceSystem}/v1/{feed.Resource}";

        var operation = document["paths"]?[route]?["get"];
        Assert.True(operation is not null, $"العقد المنشور لمجال {feed.SourceSystem} لا يصف GET {route} الذي يقرؤه المسار {feed.Name}.");
        var page = Resolve(document, operation["responses"]?["200"]?["content"]?["application/json"]?["schema"]);
        var record = Resolve(document, page?["properties"]?["items"]?["items"]);
        Assert.True(record?["properties"] is JsonObject, $"GET {route}: لا يصف المنشور سجلات الصفحة (items).");

        var problems = Compare(document, feed.RecordType, record!, Direction.Read);

        Assert.True(problems.Count == 0,
            $"سجل المنصة {feed.RecordType.Name} لا يطابق ما ينشره العقد في GET {route}:\n  - {string.Join("\n  - ", problems)}");
    }

    [Theory]
    [MemberData(nameof(ConformanceSends.All), MemberType = typeof(ConformanceSends))]
    public async Task EveryFieldThePlatformSends_IsPublished(string resourceName)
    {
        var resource = OutboundResources.All.Single(r => r.Name == resourceName);
        var document = JsonNode.Parse(await File.ReadAllTextAsync(PublishedPath(resource.System), Cancellation))!.AsObject();
        var route = $"/{resource.System}/v1/{resource.Path}";

        var operation = document["paths"]?[route]?["post"];
        Assert.True(operation is not null, $"العقد المنشور لمجال {resource.System} لا يصف POST {route} الذي ترسل إليه المنصة.");
        var body = Resolve(document, operation["requestBody"]?["content"]?["application/json"]?["schema"]);
        Assert.True(body?["properties"] is JsonObject, $"POST {route}: لا يصف المنشور حمولة الطلب.");

        var problems = Compare(document, resource.PayloadType, body!, Direction.Send);

        Assert.True(problems.Count == 0,
            $"حمولة المنصة {resource.PayloadType.Name} لا تطابق ما ينشره العقد في POST {route}:\n  - {string.Join("\n  - ", problems)}");
    }

    /// <summary>في القراءة يلزم العقدُ ما لا تقبله المنصة فارغاً؛ وفي الإرسال تلزم المنصةُ نفسها بما يلزمه العقد بقيمة.</summary>
    private enum Direction
    {
        Read,
        Send,
    }

    private static string PublishedPath(string system) => Path.Combine(PermissionMatrix.RepositoryRoot(), Folder, $"{system}.json");

    /// <summary>
    /// كل خاصية عامة في نوع المنصة: موصوفة بنوع متوافق. وفي القراءة غير الفارغة منها مُلزَمة في العقد ولا تقبل null؛ وفي
    /// الإرسال ما يلزمه العقد بقيمة (لا يقبل null) لا تتركه المنصة فارغاً. والقوائم تُقارن بعناصرها.
    /// </summary>
    private static List<string> Compare(JsonObject document, Type type, JsonNode schema, Direction direction)
    {
        var problems = new List<string>();
        var properties = schema["properties"]!.AsObject();
        var required = Required(schema);
        var nullability = new NullabilityInfoContext();
        var verb = direction == Direction.Read ? "تقرؤه" : "ترسله";
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (properties[name] is not JsonObject propertySchema)
            {
                problems.Add($"{name}: {verb} المنصة ولا يصفه العقد.");
                continue;
            }

            var types = Types(propertySchema);
            var clrType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (JsonType(clrType) is not { } expected)
            {
                problems.Add($"{name}: النوع {clrType.Name} لا يعرفه هذا الاختبار؛ أضفه إلى JsonType.");
            }
            else if (!types.Contains(expected))
            {
                problems.Add($"{name}: نوعه في العقد [{string.Join(", ", types)}] والمنصة {verb} {expected}.");
            }
            else if (ElementType(clrType) is { } element)
            {
                var items = Resolve(document, propertySchema["items"]);
                if (items?["properties"] is not JsonObject)
                {
                    problems.Add($"{name}: لا يصف العقد عناصر القائمة.");
                }
                else
                {
                    problems.AddRange(Compare(document, element, items, direction).Select(p => $"{name}[].{p}"));
                }
            }

            var notNull = nullability.Create(property).ReadState == NullabilityState.NotNull;
            if (direction == Direction.Read && notNull && !required.Contains(name))
            {
                problems.Add($"{name}: المنصة لا تقبله فارغاً، والعقد لا يُلزم به.");
            }

            if (direction == Direction.Read && notNull && types.Contains("null"))
            {
                problems.Add($"{name}: المنصة لا تقبله فارغاً، والعقد يسمح بـ null.");
            }

            // الحقل اللازم في العقد ترسله المنصة دائماً (تسلسل null أيضاً)؛ فالمشكلة أن يرفض العقد null والمنصة قد ترسله
            if (direction == Direction.Send && required.Contains(name) && !types.Contains("null") && !notNull)
            {
                problems.Add($"{name}: يلزمه العقد بقيمة، والمنصة قد ترسله فارغاً.");
            }
        }

        return problems;
    }

    private static string? JsonType(Type type) => type switch
    {
        _ when type == typeof(string) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(Guid) => "string",
        _ when type == typeof(bool) => "boolean",
        _ when type == typeof(int) || type == typeof(long) => "integer",
        _ when type == typeof(decimal) || type == typeof(double) => "number",
        _ when ElementType(type) is not null => "array",
        _ => null,
    };

    /// <summary>نوع العنصر في قائمة سجلات (<c>IReadOnlyList&lt;T&gt;</c> وما يشبهها)؛ null لغير القوائم.</summary>
    private static Type? ElementType(Type type) =>
        type != typeof(string) && type.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(type)
            ? type.GetGenericArguments()[0]
            : null;

    private static HashSet<string> Types(JsonObject schema) => schema["type"] switch
    {
        JsonArray array => array.Select(t => t!.GetValue<string>()).ToHashSet(StringComparer.Ordinal),
        JsonValue value => [value.GetValue<string>()],
        _ => [],
    };

    private static HashSet<string> Required(JsonNode? schema) =>
        schema?["required"] is JsonArray array ? array.Select(n => n!.GetValue<string>()).ToHashSet(StringComparer.Ordinal) : [];

    /// <summary>يتبع <c>$ref</c> إلى <c>components/schemas</c> حتى النموذج نفسه.</summary>
    private static JsonNode? Resolve(JsonObject document, JsonNode? schema)
    {
        const string prefix = "#/components/schemas/";
        for (var depth = 0; depth < 8 && schema?["$ref"]?.GetValue<string>() is { } reference; depth++)
        {
            schema = reference.StartsWith(prefix, StringComparison.Ordinal) ? document["components"]?["schemas"]?[reference[prefix.Length..]] : null;
        }

        return schema;
    }
}
