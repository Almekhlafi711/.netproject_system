using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SmartRep.Governance.Domain.Records;
using SmartRep.Identity.Domain.SignIns;
using SmartRep.Infrastructure.Common.Persistence.Auditing;
using SmartRep.Integration.Domain;
using SmartRep.Notifications.Domain.Conversations;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// تغطية سجل التدقيق (F3.12): حكم كل كيان في Domain من نموذج EF لكل وحدة ومن علامات التدقيق، وكل تعديل مباشر في القاعدة
/// لا يمر بالمعترض. تُولَّد وتُقارن بالوثيقة المعتمدة <c>docs/security/audit-coverage.md</c> كمصفوفة الصلاحيات، فلا يخرج
/// كيان من السجل ولا يُضاف تعديل جماعي بصمت.
/// </summary>
public static partial class AuditCoverage
{
    public const string RelativePath = "docs/security/audit-coverage.md";

    /// <summary>متغير البيئة الذي يعيد توليد الوثيقة بعد مراجعة التغيير واعتماده.</summary>
    public const string UpdateVariable = "SMARTREP_UPDATE_AUDIT";

    /// <summary>كيف يسلم تعديل مباشر في القاعدة من قاعدة «لا تعديل بلا أثر».</summary>
    public enum BulkWriteKind
    {
        /// <summary>على كيان معلَّم غير مدقق.</summary>
        NotAuditedEntity,

        /// <summary>على خصائص معلَّمة غير مدققة في كيان مدقق (قياس استخدام).</summary>
        NotAuditedProperties,

        /// <summary>على كيان مدقق، ويكتب سطره صراحة في معاملته.</summary>
        ExplicitAudit,

        /// <summary>لا يمس صفوف بيانات (أوصاف المخطط، سياق الجلسة).</summary>
        NoRows,
    }

    /// <summary>تعديل مباشر مراجَع: عدد مواضعه في الملف، وحكمه، وكيانه، وسببه، والخصائص التي يمسها إن كانت محددة.</summary>
    public sealed record BulkWrite(int Count, BulkWriteKind Kind, Type? Entity, string Reason, params string[] Properties);

    /// <summary>
    /// كل ملف فيه تعديل أو حذف مباشر (<c>ExecuteUpdate</c>، <c>ExecuteDelete</c>) أو SQL مباشر، بمراجعته. موضع جديد خارج
    /// القائمة، أو عدد مختلف، أو سطر لم يعد ملفه كذلك: يُفشل البناء.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, BulkWrite> ReviewedBulkWrites = new Dictionary<string, BulkWrite>(StringComparer.Ordinal)
    {
        ["backend/src/Modules/Identity/SmartRep.Identity.Application/Auth/PurgeSignInEvents.cs"] = new(
            1, BulkWriteKind.ExplicitAudit, typeof(SignInEvent), "حذف ما تجاوز مدة الاحتفاظ: كل دفعة تكتب سطرها (العدد والحد) في معاملتها"),
        ["backend/src/Modules/Integration/SmartRep.Integration.Infrastructure/Security/ApiKeyAuthenticationHandler.cs"] = new(
            1, BulkWriteKind.NotAuditedProperties, typeof(ApiClient), "آخر استخدام للمفتاح وعدّاده مع كل طلب",
            nameof(ApiClient.LastUsedAtUtc), nameof(ApiClient.LastUsedIp), nameof(ApiClient.UsageCount)),
        ["backend/src/Modules/Notifications/SmartRep.Notifications.Application/Messaging/MessagingCommands.cs"] = new(
            1, BulkWriteKind.NotAuditedEntity, typeof(ConversationParticipant), "وقت آخر قراءة للمشارك في المراسلة"),
        ["backend/src/Modules/Governance/SmartRep.Governance.Infrastructure/Services/IdempotencyStore.cs"] = new(
            3, BulkWriteKind.NotAuditedEntity, typeof(IdempotentRequest),
            "حجز مفتاح الطلب وإيجاره وادعاؤه في معاملة العملية وحفظ رده وتحريره (F7.1)، وحذف المنتهي: سجل تقني غير مدقق"),
        ["backend/src/Modules/Sales/SmartRep.Sales.Infrastructure/SalesSeeder.cs"] = new(
            2, BulkWriteKind.NotAuditedEntity, typeof(DocumentSequence), "بيانات العرض: تحريك عدّاد الترقيم بعد آخر رقم مزروع، وقراءته"),
        ["backend/src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/DocumentNumbering.cs"] = new(
            1, BulkWriteKind.NotAuditedEntity, typeof(DocumentSequence), "الرقم الرسمي التالي للمستند (MERGE بقفل في معاملة المستند)"),
        ["backend/src/Modules/Customers/SmartRep.Customers.Infrastructure/Persistence/SqlCodeGenerator.cs"] = new(
            1, BulkWriteKind.NotAuditedEntity, typeof(DocumentSequence), "رمز العميل المحلي التالي"),
        ["backend/src/Modules/Field/SmartRep.Field.Infrastructure/Persistence/SqlFieldNumbers.cs"] = new(
            1, BulkWriteKind.NotAuditedEntity, typeof(DocumentSequence), "رقم مستند الميدان التالي"),
        ["backend/src/Modules/Inventory/SmartRep.Inventory.Infrastructure/Persistence/SqlDocumentNumbers.cs"] = new(
            1, BulkWriteKind.NotAuditedEntity, typeof(DocumentSequence), "رقم مستند المخزون التالي"),
        ["backend/src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/Documentation/SchemaDocumentation.cs"] = new(
            2, BulkWriteKind.NoRows, null, "أوصاف الجداول والأعمدة في القاعدة (extended properties) عند الإقلاع"),
        ["backend/src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/Interceptors/SessionContextInterceptor.cs"] = new(
            1, BulkWriteKind.NoRows, null, "سياق الجلسة لعزل الصفوف (sp_set_session_context) عند فتح الاتصال"),
        ["backend/src/Modules/Inventory/SmartRep.Inventory.Infrastructure/Persistence/ToleranceLock.cs"] = new(
            1, BulkWriteKind.NoRows, null, "قفل السقف اليومي للتسوية الآلية (sp_getapplock) في معاملة الاستلام، لا يكتب صفاً"),
        ["backend/src/Modules/Sales/SmartRep.Sales.Infrastructure/Persistence/SalesUnitOfWork.cs"] = new(
            1, BulkWriteKind.NoRows, null, "قفلا ائتمان العميل وسيارة المندوب (sp_getapplock) في معاملة البيع والاعتماد (F7.4)، لا يكتب صفاً"),
    };

    /// <summary>حكم كل كيان في Domain، مرة لكل نوع، مرتباً بالوحدة ثم الاسم.</summary>
    public static List<(string Module, IEntityType Type, AuditRule Rule)> Entities(IEnumerable<DbContext> contexts) =>
        contexts
            .SelectMany(db => db.Model.GetEntityTypes())
            .Where(t => AuditPolicy.IsDomainEntity(t.ClrType))
            .DistinctBy(t => t.Name)
            .Select(t => (Module: t.GetSchema() ?? "dbo", Type: t, Rule: AuditPolicy.For(t)))
            .OrderBy(e => e.Module, StringComparer.Ordinal)
            .ThenBy(e => Display(e.Type), StringComparer.Ordinal)
            .ToList();

    /// <summary>مواضع التعديل المباشر وSQL المباشر في كود الخادم (دون الـ Migrations)، لكل ملف بمساره من جذر المستودع.</summary>
    public static Dictionary<string, int> ScanBulkWrites(string repositoryRoot)
    {
        var source = Path.Combine(repositoryRoot, "backend", "src");
        return Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsGenerated(f))
            .Select(f => (Path: Path.GetRelativePath(repositoryRoot, f).Replace('\\', '/'), Count: BulkWriteCall().Count(File.ReadAllText(f))))
            .Where(f => f.Count > 0)
            .ToDictionary(f => f.Path, f => f.Count, StringComparer.Ordinal);
    }

    /// <summary>الخصائص التي يضبطها <c>SetProperty</c> في الملف.</summary>
    public static HashSet<string> SetProperties(string file) =>
        SetPropertyTarget().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    public static bool IsNotAudited(MemberInfo member) =>
        member.GetCustomAttribute<NotAuditedAttribute>() is { Reason.Length: > 0 };

    public static string Generate(IEnumerable<DbContext> contexts)
    {
        var entities = Entities(contexts);
        var audited = entities.Count(e => e.Rule.IsAudited);
        var sb = new StringBuilder();
        sb.AppendLine("# تغطية سجل التدقيق");
        sb.AppendLine();
        sb.AppendLine("> **مولَّدة، لا تُعدَّل يدوياً.** من نموذج EF لكل وحدة ومن علامات التدقيق في الكود (F3.12)، ويقارنها الاختبار");
        sb.AppendLine($"> `AuditCoverageTests` بهذه النسخة: أي كيان أو تعديل مباشر يتغير حكمه يُفشل البناء حتى تُراجَع، ثم تُعاد بـ `{UpdateVariable}=1`.");
        sb.AppendLine();
        sb.AppendLine("**القاعدة:** كل كيان في Domain يُدقَّق — إضافته وتعديله وحذفه، والحقول والقيمتان قبل وبعد، والمنفّذ والوقت، وجذره —");
        sb.AppendLine("ما لم يحمل `[NotAudited]` بسبب مكتوب. والتابع يُكتب بجذره (القائمة لسطر سعرها، والدور لصلاحيته)، فيُسأل السجل عن");
        sb.AppendLine("الجذر بأبنائه: `GET /api/v1/gov/audit-logs?rootEntityType=PriceList&rootEntityId=…`. وما تكتبه المزامنة يُنسب إلى");
        sb.AppendLine("`system:erp-sync`، وما يكتبه النظام بلا مستخدم إلى `system`.");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"## الكيانات ({audited} مدقق، {entities.Count - audited} غير مدقق)");
        sb.AppendLine();
        sb.AppendLine("| الوحدة | الكيان | التدقيق | الجذر | السبب، أو ما لا يُكتب منه |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var (module, type, rule) in entities)
        {
            var root = !rule.IsAudited ? "" : rule.RootKey is null ? "جذر" : $"`{rule.RootType}`";
            var note = rule.IsAudited ? SkippedOwnProperties(type) : rule.NotAuditedReason!;
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {module} | `{Display(type)}` | {(rule.IsAudited ? "✅" : "⛔ غير مدقق")} | {root} | {note} |");
        }

        sb.AppendLine();
        sb.AppendLine("## التعديل المباشر في القاعدة وSQL المباشر");
        sb.AppendLine();
        sb.AppendLine("لا يمر بالمعترض، فلا يُسمح به على المدقق إلا وهو يكتب سطره صراحة في معاملته.");
        sb.AppendLine();
        sb.AppendLine("| الملف | المواضع | الحكم | الكيان | السبب |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var (path, write) in ReviewedBulkWrites.OrderBy(w => w.Key, StringComparer.Ordinal))
        {
            var kind = write.Kind switch
            {
                BulkWriteKind.NotAuditedEntity => "كيان غير مدقق",
                BulkWriteKind.NotAuditedProperties => $"خصائص غير مدققة: {string.Join("، ", write.Properties.Select(p => $"`{p}`"))}",
                BulkWriteKind.ExplicitAudit => "يكتب سطره صراحة",
                _ => "لا صفوف بيانات",
            };
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"| `{path["backend/".Length..]}` | {write.Count} | {kind} | {(write.Entity is null ? "—" : $"`{write.Entity.Name}`")} | {write.Reason} |");
        }

        return sb.ToString();
    }

    /// <summary>اسم الكيان، والمملوك باسم مالكه (المرفق في المصروف غير المرفق في العهدة).</summary>
    public static string Display(IEntityType type) =>
        type.FindOwnership() is { PrincipalToDependent: { } navigation } ownership
            ? $"{ownership.PrincipalEntityType.ClrType.Name}.{navigation.Name}"
            : type.ClrType.Name;

    /// <summary>خصائص الكيان المعلَّمة غير مدققة (غير ما يُتجاوز في كل كيان)، مجمّعة بسببها.</summary>
    private static string SkippedOwnProperties(IEntityType type)
    {
        var own = type.GetProperties()
            .Where(p => p.PropertyInfo is { } info && IsNotAudited(info))
            .GroupBy(p => p.PropertyInfo!.GetCustomAttribute<NotAuditedAttribute>()!.Reason, StringComparer.Ordinal)
            .Select(g => $"{string.Join("، ", g.Select(p => $"`{p.Name}`"))} ({g.Key})")
            .ToList();
        return own.Count == 0 ? "" : "لا يُكتب: " + string.Join("؛ ", own);
    }

    private static bool IsGenerated(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    [GeneratedRegex(@"\.(ExecuteUpdate|ExecuteDelete|ExecuteSqlRaw|ExecuteSqlInterpolated|ExecuteSql|SqlQueryRaw|SqlQuery|FromSqlRaw|FromSqlInterpolated|FromSql|CreateCommand)(Async)?\s*[<(]")]
    private static partial Regex BulkWriteCall();

    [GeneratedRegex(@"SetProperty\(\s*\w+\s*=>\s*\w+\.(\w+)")]
    private static partial Regex SetPropertyTarget();
}
