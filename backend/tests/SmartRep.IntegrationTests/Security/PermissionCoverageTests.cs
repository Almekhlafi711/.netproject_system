using SmartRep.Application.Abstractions.Security;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// تغطية الصلاحيات (المرحلة 0.4): السياسة الافتراضية للخادم «أي مستخدم مسجّل»، فنقطة تنسى صلاحيتها يصلها كل
/// مستخدم من كل دور. هذه الاختبارات تمنع ذلك من البناء نفسه، وتثبّت «من يرى ماذا» في وثيقة معتمدة.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PermissionCoverageTests(SmartRepApiFactory factory)
{
    /// <summary>المستخدم التجريبي لكل دور.</summary>
    public static readonly IReadOnlyDictionary<string, string> DemoUserOfRole = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Roles.SalesRep] = "rep1",
        [Roles.FieldSupervisor] = "sup1",
        [Roles.SalesManager] = "salesmgr",
        [Roles.FinanceManager] = "finance",
        [Roles.WarehouseKeeper] = "store1",
        [Roles.GeneralManager] = "gm",
        [Roles.SystemAdmin] = "admin",
        [Roles.ItAdmin] = "itadmin",
    };

    [Fact]
    public void EveryEndpoint_RequiresAPermission_OrIsAReviewedException()
    {
        var endpoints = ApiEndpointCatalog.Read(factory);
        var unprotected = endpoints.Where(e => e.Protection != EndpointProtection.Permission).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);

        var unreviewed = unprotected.Where(k => !PermissionMatrix.ReviewedExceptions.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
        Assert.True(unreviewed.Count == 0,
            "نقاط API بلا صلاحية ولم تُراجَع (يصلها كل مستخدم مسجّل من أي دور). أضف لها RequirePermission، أو سبباً مراجَعاً في " +
            $"PermissionMatrix.ReviewedExceptions:\n{string.Join("\n", unreviewed)}");

        var stale = PermissionMatrix.ReviewedExceptions.Keys.Where(k => !unprotected.Contains(k)).Order(StringComparer.Ordinal).ToList();
        Assert.True(stale.Count == 0, $"استثناءات لم تعد نقاطها موجودة أو صارت محمية؛ احذفها من القائمة:\n{string.Join("\n", stale)}");
    }

    [Fact]
    public void PermissionMatrix_MatchesTheApprovedDocument()
    {
        var generated = PermissionMatrix.Generate(ApiEndpointCatalog.Read(factory));
        var path = Path.Combine(PermissionMatrix.RepositoryRoot(), PermissionMatrix.RelativePath);

        if (Environment.GetEnvironmentVariable(PermissionMatrix.UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated);
            return;
        }

        Assert.True(File.Exists(path), $"الوثيقة المعتمدة غير موجودة: {path}. ولّدها بتشغيل الاختبارات مع {PermissionMatrix.UpdateVariable}=1 ثم راجعها.");
        var approved = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (approved != generated)
        {
            var candidate = Path.Combine(Path.GetTempPath(), "permission-matrix.generated.md");
            File.WriteAllText(candidate, generated);
            Assert.Fail(
                "تغيّرت صلاحيات الأدوار أو حماية نقاط الـ API عن الوثيقة المعتمدة docs/security/permission-matrix.md. " +
                $"قارنها بالنسخة المولَّدة ({candidate})، فإن كان التغيير مقصوداً ومراجَعاً أعد التوليد بـ {PermissionMatrix.UpdateVariable}=1.");
        }
    }

    [Fact]
    public async Task SeededRoles_HaveExactlyTheDefaultPermissions()
    {
        foreach (var (role, user) in DemoUserOfRole)
        {
            var login = await SmartRepApiFactory.LoginAsync(factory.CreateClient(), user, SmartRepApiFactory.Password, "android", $"matrix-{user}");
            login.User.Roles.ShouldBe([role]);
            login.User.Permissions.Order(StringComparer.Ordinal).ShouldBe(
                Permissions.DefaultRolePermissions[role].Order(StringComparer.Ordinal), $"صلاحيات {user} ({role}) في القاعدة تختلف عن الافتراضية في الكود");
        }
    }
}
