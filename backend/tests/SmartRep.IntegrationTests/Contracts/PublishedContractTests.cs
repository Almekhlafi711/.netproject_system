using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// يلزمه المنشور.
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
        var feed = SyncFeedCatalog.All.Single(f => f.Name == feedName);
        var document = JsonNode.Parse(await File.ReadAllTextAsync(PublishedPath(feed.SourceSystem), Cancellation))!.AsObject();
        var route = $"/{feed.SourceSystem}/v1/{feed.Resource}";

        var operation = document["paths"]?[route]?["get"];
        Assert.True(operation is not null, $"العقد المنشور لمجال {feed.SourceSystem} لا يصف GET {route} الذي يقرؤه المسار {feed.Name}.");
        var page = Resolve(document, operation["responses"]?["200"]?["content"]?["application/json"]?["schema"]);
        var record = Resolve(document, page?["properties"]?["items"]?["items"]);
        Assert.True(record?["properties"] is JsonObject, $"GET {route}: لا يصف المنشور سجلات الصفحة (items).");

        var problems = Compare(feed.RecordType, record!["properties"]!.AsObject(), Required(record));

        Assert.True(problems.Count == 0,
            $"سجل المنصة {feed.RecordType.Name} لا يطابق ما ينشره العقد في GET {route}:\n  - {string.Join("\n  - ", problems)}");
    }

    private static string PublishedPath(string system) => Path.Combine(PermissionMatrix.RepositoryRoot(), Folder, $"{system}.json");

    /// <summary>كل خاصية عامة في سجل المنصة: موصوفة بنوع متوافق، وغير الفارغة منها مُلزَمة في العقد ولا تقبل null.</summary>
    private static List<string> Compare(Type recordType, JsonObject properties, HashSet<string> required)
    {
        var problems = new List<string>();
        var nullability = new NullabilityInfoContext();
        foreach (var property in recordType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (properties[name] is not JsonObject schema)
            {
                problems.Add($"{name}: تقرؤه المنصة ولا يصفه العقد.");
                continue;
            }

            var types = Types(schema);
            var clrType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (JsonType(clrType) is not { } expected)
            {
                problems.Add($"{name}: النوع {clrType.Name} لا يعرفه هذا الاختبار؛ أضفه إلى JsonType.");
            }
            else if (!types.Contains(expected))
            {
                problems.Add($"{name}: نوعه في العقد [{string.Join(", ", types)}] والمنصة تقرؤه {expected}.");
            }

            var notNull = nullability.Create(property).ReadState == NullabilityState.NotNull;
            if (notNull && !required.Contains(name))
            {
                problems.Add($"{name}: المنصة لا تقبله فارغاً، والعقد لا يُلزم به.");
            }

            if (notNull && types.Contains("null"))
            {
                problems.Add($"{name}: المنصة لا تقبله فارغاً، والعقد يسمح بـ null.");
            }
        }

        return problems;
    }

    private static string? JsonType(Type type) => type switch
    {
        _ when type == typeof(string) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid) => "string",
        _ when type == typeof(bool) => "boolean",
        _ when type == typeof(int) || type == typeof(long) => "integer",
        _ when type == typeof(decimal) || type == typeof(double) => "number",
        _ => null,
    };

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
