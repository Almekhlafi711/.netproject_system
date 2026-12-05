using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Infrastructure.Common.Persistence.Auditing;
using SmartRep.IntegrationTests.Infrastructure;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// اختبارات معمارية لسجل التدقيق (F3.12، قرار بوابة سبرنت 3): كل كيان في Domain مدقق بجذر واحد أو معلَّم «غير مدقق» بسببه،
/// وكل تعديل مباشر في القاعدة مراجَع: على غير المدقق، أو يكتب سطره صراحة. والحكم كله في وثيقة معتمدة مولَّدة.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuditCoverageTests(SmartRepApiFactory factory)
{
    [Fact]
    public void EveryDomainEntity_IsAuditedUnderOneRoot_OrMarkedNotAuditedWithAReason()
    {
        using var scope = factory.Services.CreateScope();
        var entities = AuditCoverage.Entities(ModuleContexts(scope.ServiceProvider));
        entities.Count.ShouldBeGreaterThan(80, "لم تُقرأ نماذج الوحدات كلها");

        var problems = new List<string>();
        foreach (var (_, type, rule) in entities)
        {
            var name = AuditCoverage.Display(type);
            if (!rule.IsAudited)
            {
                if (rule.NotAuditedReason!.Trim().Length < 10)
                {
                    problems.Add($"{name}: علامة «غير مدقق» بلا سبب مكتوب");
                }

                if (typeof(IAuditable).IsAssignableFrom(type.ClrType))
                {
                    problems.Add($"{name}: يحمل أعمدة «أنشأه/عدّله» (IAuditable) ومعلَّم «غير مدقق» معاً");
                }

                continue;
            }

            if (rule.Problem is not null)
            {
                problems.Add($"{name}: {rule.Problem}");
            }

            // الجذر جذر فعلاً: مدقق، ولا جذر فوقه، فيُسأل السجل عنه بأبنائه كلهم
            if (rule.RootKey is { } key && AuditPolicy.For(key.PrincipalEntityType) is { } parent && (!parent.IsAudited || parent.RootKey is not null))
            {
                problems.Add($"{name}: جذره {rule.RootType} ليس جذراً مدققاً");
            }
        }

        foreach (var property in entities.SelectMany(e => e.Type.GetProperties()).Where(p => p.PropertyInfo is not null))
        {
            if (property.PropertyInfo!.GetCustomAttributes(typeof(NotAuditedAttribute), false) is [NotAuditedAttribute { Reason: var reason }] && reason.Trim().Length < 10)
            {
                problems.Add($"{property.DeclaringType.ClrType.Name}.{property.Name}: علامة «غير مدقق» بلا سبب مكتوب");
            }
        }

        Assert.True(problems.Count == 0, "كيانات بلا حكم تدقيق صحيح:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void DirectWritesAndRawSql_AreReviewed_AndNeverTouchAuditedDataSilently()
    {
        var root = PermissionMatrix.RepositoryRoot();
        var found = AuditCoverage.ScanBulkWrites(root);

        var unreviewed = found.Where(f => !AuditCoverage.ReviewedBulkWrites.TryGetValue(f.Key, out var w) || w.Count != f.Value)
            .Select(f => $"{f.Key}: {f.Value} موضع").ToList();
        Assert.True(unreviewed.Count == 0,
            "تعديل مباشر أو SQL مباشر لم يُراجَع (لا يمر بالمعترض فلا يُدقَّق). اجعله على كيان غير مدقق، أو اكتب سطره صراحة بـ IAuditTrail " +
            $"في معاملته، ثم أضفه إلى AuditCoverage.ReviewedBulkWrites:\n{string.Join("\n", unreviewed)}");

        var stale = AuditCoverage.ReviewedBulkWrites.Keys.Where(k => !found.ContainsKey(k)).ToList();
        Assert.True(stale.Count == 0, $"مراجعات لم يعد في ملفها تعديل مباشر؛ احذفها:\n{string.Join("\n", stale)}");

        var problems = new List<string>();
        foreach (var (path, write) in AuditCoverage.ReviewedBulkWrites)
        {
            var file = Path.Combine(root, path);
            switch (write.Kind)
            {
                case AuditCoverage.BulkWriteKind.NotAuditedEntity when !AuditCoverage.IsNotAudited(write.Entity!):
                    problems.Add($"{path}: {write.Entity!.Name} مدقق، والتعديل المباشر يتجاوز سجله");
                    break;
                case AuditCoverage.BulkWriteKind.NotAuditedProperties:
                    var touched = AuditCoverage.SetProperties(file);
                    if (!touched.SetEquals(write.Properties))
                    {
                        problems.Add($"{path}: يضبط {string.Join(", ", touched)} والمراجَع {string.Join(", ", write.Properties)}");
                    }

                    problems.AddRange(write.Properties
                        .Where(p => write.Entity!.GetProperty(p) is not { } info || !AuditCoverage.IsNotAudited(info))
                        .Select(p => $"{path}: {write.Entity!.Name}.{p} مدققة، والتعديل المباشر يتجاوز سجلها"));
                    break;
                case AuditCoverage.BulkWriteKind.ExplicitAudit when !File.ReadAllText(file).Contains(".Bulk(", StringComparison.Ordinal):
                    problems.Add($"{path}: لا يكتب سطر تدقيقه (IAuditTrail.Bulk)");
                    break;
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void AuditCoverage_MatchesTheApprovedDocument()
    {
        using var scope = factory.Services.CreateScope();
        var generated = AuditCoverage.Generate(ModuleContexts(scope.ServiceProvider));
        var path = Path.Combine(PermissionMatrix.RepositoryRoot(), AuditCoverage.RelativePath);

        if (Environment.GetEnvironmentVariable(AuditCoverage.UpdateVariable) == "1")
        {
            File.WriteAllText(path, generated);
            return;
        }

        Assert.True(File.Exists(path), $"الوثيقة المعتمدة غير موجودة: {path}. ولّدها بـ {AuditCoverage.UpdateVariable}=1 ثم راجعها.");
        var approved = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (approved != generated)
        {
            var candidate = Path.Combine(Path.GetTempPath(), "audit-coverage.generated.md");
            File.WriteAllText(candidate, generated);
            Assert.Fail(
                $"تغيّر حكم التدقيق لكيان أو لتعديل مباشر عن الوثيقة المعتمدة {AuditCoverage.RelativePath}. قارنها بالمولَّدة " +
                $"({candidate})، فإن كان التغيير مقصوداً ومراجَعاً أعد التوليد بـ {AuditCoverage.UpdateVariable}=1.");
        }
    }

    /// <summary>سياقات الوحدات كما يحمّلها الخادم.</summary>
    private static List<DbContext> ModuleContexts(IServiceProvider services) =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("SmartRep.", StringComparison.Ordinal) == true)
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(t))
            .Select(services.GetService)
            .OfType<DbContext>()
            .ToList();
}
