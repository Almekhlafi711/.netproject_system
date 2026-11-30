using System.Globalization;
using System.Text;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// مصفوفة الصلاحيات المعتمدة: تُولَّد من الكود نفسه (الأدوار الافتراضية، والصلاحيات، وبيانات تفويض كل نقطة API)،
/// وتُقارن بالوثيقة المعتمدة <c>docs/security/permission-matrix.md</c>. أي تغيير في صلاحية دور أو في حماية نقطة
/// يُفشل الاختبار حتى تُراجَع الوثيقة وتُعتمد من جديد، فلا يتغير «من يرى ماذا» بصمت.
/// </summary>
public static class PermissionMatrix
{
    public const string RelativePath = "docs/security/permission-matrix.md";

    /// <summary>متغير البيئة الذي يعيد توليد الوثيقة بعد مراجعة التغيير واعتماده.</summary>
    public const string UpdateVariable = "SMARTREP_UPDATE_MATRIX";

    /// <summary>ترتيب الأدوار في الوثيقة: من الميدان إلى الإدارة، ثم الأدوار الإدارية بلا عمل تجاري.</summary>
    public static readonly string[] RoleOrder =
    [
        Roles.SalesRep, Roles.FieldSupervisor, Roles.SalesManager, Roles.FinanceManager, Roles.WarehouseKeeper,
        Roles.GeneralManager, Roles.SystemAdmin, Roles.ItAdmin,
    ];

    /// <summary>
    /// النقاط التي لا تُحمى بصلاحية، كل منها بسبب مراجَع. أي نقطة جديدة بلا صلاحية خارج هذه القائمة تُفشل البناء،
    /// وأي سطر هنا لم تعد نقطته موجودة يُفشله أيضاً، فتبقى القائمة مطابقة للواقع.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ReviewedExceptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // ---- عامة: قبل الدخول ----
        ["POST /api/v1/auth/login"] = "الدخول نفسه؛ محمي بحد 10 محاولات في الدقيقة وقفل الحساب بعد 5 محاولات فاشلة.",
        ["POST /api/v1/auth/refresh"] = "تجديد الجلسة بتوكن التجديد (Cookie محمية أو جسم الطلب في الهاتف) مع كشف إعادة الاستخدام.",
        ["POST /api/v1/auth/logout"] = "إبطال توكن التجديد المقدَّم فقط؛ لا يكشف شيئاً ولا يمس جلسة غير صاحبه.",
        ["GET /api/v1/auth/demo-accounts"] = "حسابات العرض: لا يُسجَّل المسار أصلاً خارج بيئة التطوير ودون تفعيل صريح.",
        ["POST /api/v1/auth/demo-login"] = "الدخول السريع لحسابات العرض: التطوير فقط بالشرط نفسه.",

        // ---- الأنظمة الخارجية: مفتاح API بنطاقات ----
        ["GET /api/v1/external/ping"] = "عميل API خارجي بمفتاحه؛ لا تقبل جلسة مستخدم.",
        ["GET /api/v1/external/batches"] = "عميل API خارجي بنطاق batches.read.",
        ["GET /api/v1/external/batches/{id:guid}"] = "عميل API خارجي بنطاق batches.read.",
        ["POST /api/v1/external/batches/{id:guid}/ack"] = "عميل API خارجي بنطاق batches.ack.",

        // ---- ذاتية: كل مستخدم مسجّل لشأنه هو فقط ----
        ["GET /api/v1/auth/me"] = "بيانات المستخدم نفسه وصلاحياته.",
        ["POST /api/v1/auth/change-password"] = "تغيير المستخدم كلمة مروره هو بعد إدخال الحالية.",
        ["GET /api/v1/notify/alerts"] = "إشعارات المستخدم نفسه فقط.",
        ["POST /api/v1/notify/alerts/read-all"] = "تعليم إشعارات المستخدم نفسه مقروءة.",
        ["POST /api/v1/notify/alerts/{id:guid}/read"] = "تعليم إشعار يخص المستخدم نفسه (الاستعلام مقيد بصاحبه).",
        ["GET /api/v1/notify/notes/mine"] = "ملاحظات الأداء الموجهة للمستخدم نفسه.",
        ["POST /api/v1/notify/notes/{id:guid}/ack"] = "اطلاع المستخدم على ملاحظة موجهة إليه هو (الاستعلام مقيد بصاحبها).",
        ["GET /api/v1/gov/approvals"] = "طلبات الاعتماد التي قدّمها المستخدم أو تقع ضمن مستوى صلاحيته في الاعتماد؛ مقيدة في الاستعلام.",
        ["GET /api/v1/gov/approvals/stats"] = "أعداد الطلبات نفسها المقيدة أعلاه.",
        ["GET /api/v1/field/attachments/{kind}/{id:guid}"] =
            "مرفق مصروف أو محضر عهدة؛ مقيد بنطاق المستخدم في قاعدة البيانات. تحسين مخطط في وحدة الميدان: صلاحية صريحة فوق النطاق.",
    };

    public static string Generate(IReadOnlyList<ApiEndpoint> endpoints)
    {
        var md = new StringBuilder();
        md.AppendLine("# مصفوفة الصلاحيات");
        md.AppendLine();
        md.AppendLine("> **وثيقة معتمدة مولَّدة من الكود.** تُقارن آلياً بالكود في كل تشغيل للاختبارات (`PermissionCoverageTests`):");
        md.AppendLine("> أي تغيير في صلاحيات دور أو في حماية نقطة API يُفشل الاختبار حتى تُراجَع هذه الوثيقة وتُعتمد ثم يُعاد توليدها");
        md.AppendLine(CultureInfo.InvariantCulture, $"> بتشغيل الاختبارات مع `{UpdateVariable}=1`. لا تُعدَّل يدوياً.");
        md.AppendLine();
        md.AppendLine("الصلاحيات في القسم 1 هي **الأساسية** لكل وظيفة، ثابتة بالكود: الزرع يطابقها في القاعدة مع كل تشغيل، ولا تُعدَّل من");
        md.AppendLine("الواجهة (ADR-0006). ما يحتاجه موظف بعينه فوق وظيفته يُمنح له **صلاحية إضافية** بسبب ومدة اختيارية (القسم 3).");
        md.AppendLine();

        AppendRoles(md);
        AppendSeparationOfDuties(md);
        AppendAdditionalPermissions(md);
        AppendEndpoints(md, endpoints);
        AppendExceptions(md, endpoints);
        return md.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static void AppendRoles(StringBuilder md)
    {
        md.AppendLine("## 1. الأدوار وصلاحياتها الأساسية");
        md.AppendLine();
        md.AppendLine("| الصلاحية | المعنى | " + string.Join(" | ", RoleOrder.Select(r => Roles.ArabicNames[r])) + " |");
        md.AppendLine("|---|---|" + string.Concat(RoleOrder.Select(_ => "---|")));
        foreach (var module in Permissions.All.GroupBy(p => p.Module))
        {
            md.AppendLine("| **" + module.Key + "** | |" + string.Concat(RoleOrder.Select(_ => " |")));
            foreach (var permission in module)
            {
                var marks = RoleOrder.Select(r => Permissions.DefaultRolePermissions[r].Contains(permission.Code) ? "✓" : "");
                md.AppendLine("| `" + permission.Code + "` | " + permission.ArabicName + " | " + string.Join(" | ", marks) + " |");
            }
        }

        md.AppendLine("| **المجموع** | |" + string.Concat(RoleOrder.Select(r => $" {Permissions.DefaultRolePermissions[r].Count} |")));
        md.AppendLine();
    }

    private static void AppendSeparationOfDuties(StringBuilder md)
    {
        md.AppendLine("## 2. فصل المهام");
        md.AppendLine();
        md.AppendLine("صلاحيات لا تجتمع لمستخدم واحد (FR-35)، أساسيةً كانت أو إضافية، تُرفض عند تغيير أدوار المستخدم أو منحه صلاحية إضافية:");
        md.AppendLine();
        md.AppendLine("| الصلاحية الأولى | لا تجتمع مع |");
        md.AppendLine("|---|---|");
        var names = Permissions.All.ToDictionary(p => p.Code, p => p.ArabicName, StringComparer.Ordinal);
        foreach (var (first, second) in Permissions.ConflictingPairs)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"| `{first}` ({names[first]}) | `{second}` ({names[second]}) |");
        }

        md.AppendLine();
        md.AppendLine("وقواعد مكمّلة في منطق العمل: لا يعتمد المستخدم طلباً أنشأه بنفسه (BR-02)، ولا يملك مسؤول النظام ولا مسؤول");
        md.AppendLine("تقنية المعلومات أي صلاحية تجارية (BR-03، ظاهر في القسم 1).");
        md.AppendLine();
    }

    private static void AppendAdditionalPermissions(StringBuilder md)
    {
        var grantors = RoleOrder.Where(r => Permissions.DefaultRolePermissions[r].Contains(Permissions.Identity.PermissionsGrant)).Select(r => Roles.ArabicNames[r]);
        var names = Permissions.All.ToDictionary(p => p.Code, p => p.ArabicName, StringComparer.Ordinal);
        md.AppendLine("## 3. الصلاحيات الإضافية (ADR-0006)");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"يمنحها لموظف بعينه: {string.Join("، ", grantors)} (صلاحية `{Permissions.Identity.PermissionsGrant}`)، بسبب إلزامي ومدة اختيارية،");
        md.AppendLine("ويسحبها أيٌّ منهم بسبب. المنح والسحب يسريان فوراً، والمنتهية مدتها تسقط في لحظتها. القيود:");
        md.AppendLine();
        md.AppendLine("1. لا يمنح أحدٌ نفسه.");
        md.AppendLine("2. صلاحيات التحكم في الوصول لا تُمنح إضافياً: " + string.Join("، ", Permissions.NonGrantable.Order(StringComparer.Ordinal).Select(p => $"`{p}` ({names[p]})")) + ".");
        md.AppendLine("3. لا صلاحية تجارية لمسؤول النظام ولا لمسؤول تقنية المعلومات (BR-03).");
        md.AppendLine("4. لا تجتمع صلاحيتان متعارضتان (القسم 2) بين الأساسية والإضافية السارية والجديدة.");
        md.AppendLine();
        md.AppendLine("ولا تُمنح صلاحية هي ضمن وظيفة الموظف أصلاً، ولا تُغيَّر وظيفته إلى ما يخالف صلاحياته الإضافية السارية.");
        md.AppendLine();
    }

    private static void AppendEndpoints(StringBuilder md, IReadOnlyList<ApiEndpoint> endpoints)
    {
        var permissionEndpoints = endpoints.Where(e => e.Protection == EndpointProtection.Permission).ToList();
        md.AppendLine("## 4. نقاط الـ API المحمية بصلاحية");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"{permissionEndpoints.Count} نقطة من {endpoints.Count}. «أو» = تكفي إحدى الصلاحيات؛ وتعدد السطور في الخانة = يلزم الجميع.");
        md.AppendLine();
        foreach (var module in permissionEndpoints.GroupBy(e => ModuleOf(e.Route)))
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"### `{module.Key}`");
            md.AppendLine();
            md.AppendLine("| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |");
            md.AppendLine("|---|---|---|---|");
            foreach (var endpoint in module)
            {
                var required = string.Join("<br/>", endpoint.PermissionGroups.Select(g => string.Join(" أو ", g.Select(p => $"`{p}`"))));
                var holders = RoleOrder
                    .Where(r => endpoint.AllowsPermissions(Permissions.DefaultRolePermissions[r].ToHashSet(StringComparer.Ordinal)))
                    .Select(r => Roles.ArabicNames[r])
                    .ToList();
                md.AppendLine(CultureInfo.InvariantCulture, $"| {endpoint.Method} | `{endpoint.Route}` | {required} | {(holders.Count == 0 ? "**لا أحد**" : string.Join("، ", holders))} |");
            }

            md.AppendLine();
        }
    }

    private static void AppendExceptions(StringBuilder md, IReadOnlyList<ApiEndpoint> endpoints)
    {
        md.AppendLine("## 5. النقاط غير المحمية بصلاحية (مراجَعة)");
        md.AppendLine();
        md.AppendLine("| النوع | الطريقة | المسار | السبب |");
        md.AppendLine("|---|---|---|---|");
        foreach (var endpoint in endpoints.Where(e => e.Protection != EndpointProtection.Permission))
        {
            var kind = endpoint.Protection switch
            {
                EndpointProtection.Public => "عامة",
                EndpointProtection.ApiKey => "نظام خارجي",
                _ => "ذاتية",
            };
            var reason = ReviewedExceptions.TryGetValue(endpoint.Key, out var r) ? r : "**غير مراجَعة**";
            md.AppendLine(CultureInfo.InvariantCulture, $"| {kind} | {endpoint.Method} | `{endpoint.Route}` | {reason} |");
        }
    }

    private static string ModuleOf(string route)
    {
        var parts = route.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 2 ? parts[2] : route;
    }

    /// <summary>جذر المستودع (المجلد الذي فيه docs وbackend معاً) انطلاقاً من مكان تشغيل الاختبارات.</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !(Directory.Exists(Path.Combine(directory.FullName, "docs")) && Directory.Exists(Path.Combine(directory.FullName, "backend"))))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("لم يُعثر على جذر المستودع (مجلد فيه docs وbackend).");
    }
}
