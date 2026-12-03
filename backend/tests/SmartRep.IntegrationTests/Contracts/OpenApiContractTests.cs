using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.IntegrationTests.Security;

namespace SmartRep.IntegrationTests.Contracts;

/// <summary>
/// F0.3: عقد الـ API المحفوظ يطابق الكود. يُقرأ المستند من الخادم نفسه (<see cref="OpenApiContract.DocumentUrl"/>)
/// كما تقرؤه صفحة التوثيق، ويُقارن بـ <c>docs/api/openapi.json</c>. عند الفرق تسرد رسالة الفشل «أثر على الواجهة»:
/// النقاط والنماذج المضافة والمحذوفة والمعدّلة.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OpenApiContractTests(SmartRepApiFactory factory)
{
    [Fact]
    public async Task OpenApiDocument_MatchesTheSavedContract()
    {
        var response = await factory.CreateClient().GetStringAsync(OpenApiContract.DocumentUrl, TestContext.Current.CancellationToken);
        var generated = OpenApiContract.Normalize(response);
        var path = Path.Combine(PermissionMatrix.RepositoryRoot(), OpenApiContract.RelativePath);

        if (Environment.GetEnvironmentVariable(OpenApiContract.UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, generated, TestContext.Current.CancellationToken);
            return;
        }

        Assert.True(File.Exists(path), $"العقد المحفوظ غير موجود: {path}. ولّده بتشغيل الاختبارات مع {OpenApiContract.UpdateVariable}=1.");
        var approved = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (approved == generated)
        {
            return;
        }

        var candidate = Path.Combine(Path.GetTempPath(), "openapi.generated.json");
        await File.WriteAllTextAsync(candidate, generated, TestContext.Current.CancellationToken);
        var impact = OpenApiContract.Impact(approved, generated);
        Assert.Fail(
            "تغيّر عقد الـ API عن المحفوظ في docs/api/openapi.json. أثر على الواجهة:\n" +
            (impact.Count > 0 ? OpenApiContract.Describe(impact) : "تنسيق الملف فقط (لا فرق في المحتوى).\n") +
            $"النسخة المولَّدة: {candidate}. إن كان التغيير مقصوداً أعد التوليد بـ {OpenApiContract.UpdateVariable}=1، " +
            "وانقل هذه القائمة إلى قسم «أثر على الواجهة» في بطاقة السبرنت.");
    }

    [Fact]
    public void Impact_ListsAddedRemovedAndChangedOperationsAndSchemas()
    {
        const string before = """
            {"openapi":"3.1.1","info":{"title":"t","version":"v1"},
             "paths":{"/a":{"get":{"x":1},"post":{"x":1}},"/b":{"get":{"x":1}}},
             "components":{"schemas":{"A":{"type":"string"},"B":{"type":"string"}}}}
            """;
        const string after = """
            {"openapi":"3.1.1","info":{"title":"t","version":"v2"},
             "paths":{"/a":{"get":{"x":2},"post":{"x":1}},"/c":{"delete":{"x":1}}},
             "components":{"schemas":{"A":{"type":"integer"},"C":{"type":"string"}}}}
            """;

        var impact = OpenApiContract.Impact(before, after);

        Assert.Equal(
            [
                "نقاط الـ API المضافة (1):", "  - DELETE /c",
                "نقاط الـ API المحذوفة (تكسر ما يستخدمها في الواجهات) (1):", "  - GET /b",
                "نقاط الـ API المعدّلة (1):", "  - GET /a",
                "النماذج المضافة (1):", "  - C",
                "النماذج المحذوفة (تكسر ما يستخدمها في الواجهات) (1):", "  - B",
                "النماذج المعدّلة (1):", "  - A",
                "أجزاء أخرى من المستند: info",
            ],
            impact);
        Assert.Empty(OpenApiContract.Impact(before, before));
    }

    [Fact]
    public void Normalize_DropsServers_AndKeepsArabicReadable()
    {
        var normalized = OpenApiContract.Normalize("""{"servers":[{"url":"http://localhost"}],"info":{"description":"المنصة"}}""");

        Assert.DoesNotContain("servers", normalized, StringComparison.Ordinal);
        Assert.Contains("المنصة", normalized, StringComparison.Ordinal);
        Assert.EndsWith("}\n", normalized, StringComparison.Ordinal);
    }
}
