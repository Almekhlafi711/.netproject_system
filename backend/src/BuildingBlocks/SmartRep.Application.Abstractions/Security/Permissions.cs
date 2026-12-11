namespace SmartRep.Application.Abstractions.Security;

/// <summary>وصف صلاحية واحدة: رمزها، والوحدة التي تتبعها، واسمها العربي للعرض في شاشة الصلاحيات.</summary>
public sealed record PermissionDefinition(string Code, string Module, string ArabicName);

/// <summary>
/// فهرس صلاحيات النظام كله (FR-35). الصيغة الموحدة: <c>module.resource.action</c>.
/// كل Endpoint يطلب صلاحية من هذا الفهرس، وكل دور مجموعة منها.
/// إضافة ميزة جديدة = إضافة ثابت هنا + إدراجه في <see cref="All"/> + ربطه بالأدوار المناسبة.
/// </summary>
public static class Permissions
{
    public static class Organization
    {
        public const string Read = "org.structure.read";

        /// <summary>
        /// إدارة المناطق البيعية والفرق ضمن فرع المستخدم (القرار D5 في الوحدة 1). تنظيم قوة البيع قرار تجاري لمدير المبيعات؛
        /// الشركة والفروع نسخة من الـ ERP لا يديرها أحد في المنصة (ADR-0007).
        /// </summary>
        public const string Manage = "org.structure.manage";

        /// <summary>توزيع المناديب على الفرق وتكليف المشرفين بقيادتها (قرار تجاري لمدير المبيعات، لا لمسؤول النظام).</summary>
        public const string TeamsAssign = "org.teams.assign";
    }

    public static class Identity
    {
        public const string UsersRead = "identity.users.read";
        public const string UsersManage = "identity.users.manage";

        /// <summary>
        /// منح موظف بعينه صلاحية إضافية فوق صلاحيات وظيفته (بسبب ومدة اختيارية) وسحبها (ADR-0006).
        /// لمسؤول النظام والمدير العام فقط، ولا تُمنح هي نفسها إضافياً.
        /// </summary>
        public const string PermissionsGrant = "identity.permissions.grant";
    }

    public static class Catalog
    {
        public const string Read = "catalog.products.read";
        public const string PricesManage = "catalog.prices.manage";

        /// <summary>التكلفة والهامش وقيمة المخزون بالتكلفة (F3.13). صلاحية المخزون لا تكفي: المندوب يملكها ليرى رصيد سيارته.</summary>
        public const string CostRead = "catalog.cost.read";
    }

    public static class Customers
    {
        public const string Read = "customers.customers.read";
        public const string Manage = "customers.customers.manage";
        public const string Assign = "customers.assignments.manage";
        public const string ProspectSubmit = "customers.prospects.submit";
        public const string ProspectReview = "customers.prospects.review";
        public const string PartnersManage = "customers.partners.manage";
    }

    public static class Planning
    {
        public const string Read = "planning.plans.read";
        public const string Manage = "planning.plans.manage";
        public const string Approve = "planning.plans.approve";
        public const string TargetsManage = "planning.targets.manage";
    }

    public static class Field
    {
        public const string Execute = "field.trips.execute";
        public const string TrackingRead = "field.tracking.read";
        public const string ExpensesCreate = "field.expenses.create";
        public const string ClosingApprove = "field.closing.approve";
        public const string CustodyRequest = "field.custody.request";
        public const string CustodyManage = "field.custody.manage";
    }

    public static class Inventory
    {
        public const string Read = "inventory.stock.read";
        public const string RequestCreate = "inventory.requests.create";
        public const string LoadingExecute = "inventory.loading.execute";
        public const string TransferExecute = "inventory.transfers.execute";
        public const string ReceiptConfirm = "inventory.receipts.confirm";
        public const string CountPerform = "inventory.counts.perform";
        public const string AdjustmentApprove = "inventory.adjustments.approve";

        /// <summary>اعتماد تسوية فروق استلام التحويل (D5.8): مستقلة عن اعتماد الجرد، ولا تُمنح لمن يصرف أو يستلم.</summary>
        public const string VarianceApprove = "inventory.variance.approve";
    }

    public static class Sales
    {
        public const string InvoiceCreate = "sales.invoices.create";
        public const string Read = "sales.documents.read";
        public const string CollectionCreate = "sales.collections.create";
        public const string ReturnCreate = "sales.returns.create";
        public const string ReceivablesRead = "sales.receivables.read";
        public const string CreditNoteIssue = "sales.creditnotes.issue";
    }

    public static class Distribution
    {
        public const string Read = "distribution.operations.read";
        public const string Manage = "distribution.operations.manage";
    }

    public static class Governance
    {
        public const string ApprovalsDecide = "governance.approvals.decide";
        public const string AuditRead = "governance.audit.read";

        /// <summary>ضبط السياسات التقنية (الأمن، التتبع، التنبؤ): لمسؤول التقنية ومسؤول النظام (UC-30، القرار D2.2).</summary>
        public const string PoliciesTechnical = "governance.policies.technical";

        /// <summary>
        /// ضبط السياسات التجارية (حدود الاعتماد، المصروف وتسامح الإغلاق، الخطط، الخصم والمرتجع): للمدير العام صاحب القرار التجاري،
        /// لا للمسؤولَين (BR-03، القرار D2.2).
        /// </summary>
        public const string PoliciesBusiness = "governance.policies.business";
    }

    public static class Profitability
    {
        public const string Read = "profitability.reports.read";
        public const string CostParametersManage = "profitability.costparams.manage";
        public const string AlertsReceive = "profitability.alerts.receive";
        public const string RecommendationsDecide = "profitability.recommendations.decide";
    }

    public static class Notifications
    {
        public const string Messages = "notify.messages.use";
        public const string Broadcast = "notify.broadcasts.send";

        /// <summary>كتابة ملاحظات الأداء لمناديب النطاق ومتابعتها وإغلاقها (FR-39 / UC-29).</summary>
        public const string NotesWrite = "notify.notes.write";

        /// <summary>الاطلاع على ملاحظات الأداء في النطاق (المندوب يرى ملاحظاته دون صلاحية).</summary>
        public const string NotesRead = "notify.notes.read";
    }

    public static class Archive
    {
        public const string Read = "archive.records.read";
        public const string Manage = "archive.records.manage";
        public const string Review = "archive.requests.review";
        public const string Override = "archive.records.override";
    }

    public static class Integration
    {
        public const string Manage = "integration.connectors.manage";
        public const string ClientsManage = "integration.clients.manage";

        /// <summary>متابعة المزامنة مع أنظمة الشركة وطابور الإرسال ونتائجهما (قراءة فقط).</summary>
        public const string SyncRead = "integration.sync.read";
    }

    /// <summary>القائمة الكاملة مع الأسماء العربية. تُزرع في القاعدة وتُعرض في شاشة إدارة الأدوار.</summary>
    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(Organization.Read, "org", "عرض الهيكل التنظيمي"),
        new(Organization.Manage, "org", "إدارة المناطق البيعية والفرق"),
        new(Organization.TeamsAssign, "org", "توزيع المناديب على الفرق وتكليف المشرفين"),

        new(Identity.UsersRead, "identity", "عرض المستخدمين"),
        new(Identity.UsersManage, "identity", "إدارة المستخدمين ونطاق بياناتهم"),
        new(Identity.PermissionsGrant, "identity", "منح الصلاحيات الإضافية للموظفين وسحبها"),

        new(Catalog.Read, "catalog", "عرض المنتجات والأسعار"),
        new(Catalog.PricesManage, "catalog", "ضبط الحدود الدنيا للأسعار وقواعد الخصم"),
        new(Catalog.CostRead, "catalog", "رؤية التكلفة والهامش وقيمة المخزون بالتكلفة"),

        new(Customers.Read, "customers", "عرض العملاء"),
        new(Customers.Manage, "customers", "الحقول المحلية للعملاء وإيقاف الآجل الميداني"),
        new(Customers.Assign, "customers", "إسناد العملاء وتحويلهم"),
        new(Customers.ProspectSubmit, "customers", "رفع عميل مستهدف"),
        new(Customers.ProspectReview, "customers", "مراجعة العملاء المستهدفين"),
        new(Customers.PartnersManage, "customers", "إدارة الموزعين والوكلاء"),

        new(Planning.Read, "planning", "عرض خطط السير والأهداف"),
        new(Planning.Manage, "planning", "إعداد خطط السير"),
        new(Planning.Approve, "planning", "اعتماد خطط السير والأهداف"),
        new(Planning.TargetsManage, "planning", "إعداد الأهداف"),

        new(Field.Execute, "field", "تنفيذ الرحلة والزيارات"),
        new(Field.TrackingRead, "field", "متابعة الفريق على الخريطة"),
        new(Field.ExpensesCreate, "field", "تسجيل المصروفات الميدانية"),
        new(Field.ClosingApprove, "field", "اعتماد فروق الإغلاق اليومي"),
        new(Field.CustodyRequest, "field", "طلب عهدة (سلفة نقدية أو أصل)"),
        new(Field.CustodyManage, "field", "تسليم العهد وتسويتها بمحاضر موثقة"),

        new(Inventory.Read, "inventory", "عرض أرصدة المخزون"),
        new(Inventory.RequestCreate, "inventory", "طلب مخزون"),
        new(Inventory.LoadingExecute, "inventory", "تنفيذ أوامر التحميل"),
        new(Inventory.TransferExecute, "inventory", "تحويل المخزون"),
        new(Inventory.ReceiptConfirm, "inventory", "تأكيد استلام المخزون"),
        new(Inventory.CountPerform, "inventory", "جرد مخزون السيارة"),
        new(Inventory.AdjustmentApprove, "inventory", "اعتماد تسويات الجرد"),
        new(Inventory.VarianceApprove, "inventory", "اعتماد تسوية فروق الاستلام"),

        new(Sales.InvoiceCreate, "sales", "إصدار فواتير البيع"),
        new(Sales.Read, "sales", "عرض المستندات"),
        new(Sales.CollectionCreate, "sales", "تسجيل التحصيل"),
        new(Sales.ReturnCreate, "sales", "تسجيل المرتجعات"),
        new(Sales.ReceivablesRead, "sales", "عرض الذمم وأعمار الديون"),
        new(Sales.CreditNoteIssue, "sales", "إصدار إشعار دائن على فاتورة مرحّلة"),

        new(Distribution.Read, "distribution", "عرض عمليات الموزعين والوكلاء وكشوف حساباتهم"),
        new(Distribution.Manage, "distribution", "تسجيل طلبيات الموزعين والوكلاء وتحصيلاتهم ومرتجعاتهم وشحناتهم وحملاتهم"),

        new(Governance.ApprovalsDecide, "governance", "البت في طلبات الاعتماد"),
        new(Governance.AuditRead, "governance", "مراجعة سجل التدقيق"),
        new(Governance.PoliciesTechnical, "governance", "ضبط السياسات التقنية (الأمن، التتبع، التنبؤ)"),
        new(Governance.PoliciesBusiness, "governance", "ضبط السياسات التجارية (الاعتماد، الميدان، التخطيط، المبيعات)"),

        new(Profitability.Read, "profitability", "عرض تقارير الربحية"),
        new(Profitability.CostParametersManage, "profitability", "ضبط معاملات التكلفة"),
        new(Profitability.AlertsReceive, "profitability", "استقبال إنذارات الخسارة"),
        new(Profitability.RecommendationsDecide, "profitability", "البت في التوصيات"),

        new(Notifications.Messages, "notify", "المراسلات الداخلية"),
        new(Notifications.Broadcast, "notify", "إرسال الإعلانات لفريق/فرع/الشركة"),
        new(Notifications.NotesWrite, "notify", "كتابة ملاحظات الأداء للمناديب ومتابعتها"),
        new(Notifications.NotesRead, "notify", "الاطلاع على ملاحظات الأداء في النطاق"),

        new(Archive.Read, "archive", "عرض الأرشيف"),
        new(Archive.Manage, "archive", "أرشفة المستندات وإرفاقها وقفلها وطلب تعديلها"),
        new(Archive.Review, "archive", "مراجعة طلبات تعديل الأرشيف"),
        new(Archive.Override, "archive", "تجاوز قفل الأرشيف (المدير العام)"),

        new(Integration.Manage, "integration", "إدارة موصّلات التكامل"),
        new(Integration.ClientsManage, "integration", "إدارة عملاء الـ API الخارجيين"),
        new(Integration.SyncRead, "integration", "متابعة المزامنة مع أنظمة الشركة وطابور الإرسال"),
    ];

    /// <summary>
    /// الصلاحيات الأساسية لكل دور وظيفي، مستخرجة من «المهام والصلاحيات» في الجدول 1-1 (ADR-0006).
    /// ثابتة بالكود: الزرع يطابق جدول صلاحيات الأدوار معها تماماً في كل تشغيل (يضيف الناقص ويحذف الزائد)،
    /// ولا تُعدَّل من الواجهة. ما يحتاجه موظف بعينه فوق وظيفته يُمنح له «صلاحية إضافية» بسبب ومدة.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> DefaultRolePermissions =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [Roles.SalesRep] =
            [
                Catalog.Read, Customers.Read, Customers.ProspectSubmit, Planning.Read,
                Field.Execute, Field.ExpensesCreate, Field.CustodyRequest,
                Inventory.Read, Inventory.RequestCreate, Inventory.ReceiptConfirm, Inventory.CountPerform,
                Sales.InvoiceCreate, Sales.Read, Sales.CollectionCreate, Sales.ReturnCreate, Sales.ReceivablesRead,
                Notifications.Messages,
            ],
            [Roles.FieldSupervisor] =
            [
                Organization.Read, Catalog.Read, Catalog.CostRead, Customers.Read, Customers.Assign, Customers.ProspectReview,
                Planning.Read, Planning.Manage, Planning.TargetsManage,
                Field.TrackingRead, Field.ClosingApprove, Field.CustodyRequest, Inventory.Read, Inventory.AdjustmentApprove,
                Sales.Read, Sales.ReceivablesRead, Governance.ApprovalsDecide, Profitability.Read,
                Notifications.Messages, Notifications.Broadcast, Notifications.NotesWrite, Notifications.NotesRead, Archive.Read, Archive.Manage,
            ],
            [Roles.SalesManager] =
            [
                Organization.Read, Organization.Manage, Catalog.Read, Catalog.CostRead, Catalog.PricesManage,
                Customers.Read, Customers.Manage, Customers.Assign, Customers.ProspectReview, Customers.PartnersManage,
                Planning.Read, Planning.Manage, Planning.Approve, Planning.TargetsManage,
                Field.TrackingRead, Field.CustodyManage, Field.ClosingApprove, Inventory.Read, Inventory.VarianceApprove, Sales.Read, Sales.ReceivablesRead, Sales.CreditNoteIssue,
                Governance.ApprovalsDecide, Profitability.Read, Profitability.AlertsReceive,
                Profitability.RecommendationsDecide, Organization.TeamsAssign, Distribution.Read, Distribution.Manage,
                Notifications.Messages, Notifications.Broadcast, Notifications.NotesWrite, Notifications.NotesRead, Archive.Read, Archive.Manage, Archive.Review,
            ],
            [Roles.FinanceManager] =
            [
                Organization.Read, Catalog.Read, Catalog.CostRead, Customers.Read, Sales.Read, Sales.ReceivablesRead, Field.CustodyManage, Field.ClosingApprove,
                Governance.ApprovalsDecide, Profitability.Read, Profitability.CostParametersManage, Distribution.Read,
                Profitability.AlertsReceive,
                Notifications.Messages, Archive.Read, Archive.Manage,
            ],
            [Roles.WarehouseKeeper] =
            [
                Catalog.Read, Inventory.Read, Inventory.LoadingExecute, Inventory.TransferExecute, Field.CustodyManage,
                Inventory.ReceiptConfirm, Notifications.Messages, Archive.Read, Archive.Manage,
            ],
            [Roles.GeneralManager] =
            [
                Organization.Read, Catalog.Read, Catalog.CostRead, Customers.Read, Planning.Read, Planning.Approve,
                Field.TrackingRead, Field.ClosingApprove, Inventory.Read, Inventory.VarianceApprove, Sales.Read, Sales.ReceivablesRead,
                Governance.ApprovalsDecide, Governance.PoliciesBusiness, Profitability.Read, Profitability.AlertsReceive,
                Profitability.RecommendationsDecide, Organization.TeamsAssign, Distribution.Read,
                Notifications.Messages, Notifications.Broadcast, Notifications.NotesRead, Archive.Read, Archive.Review, Archive.Override,

                // المدير العام يمنح الصلاحيات الإضافية (ADR-0006)، فيحتاج رؤية الموظفين وصلاحياتهم
                Identity.UsersRead, Identity.PermissionsGrant,
            ],

            // BR-03: الأدوار الإدارية والتقنية بلا أي صلاحية تجارية.
            // مسؤول النظام يعرض الهيكل فقط ليسند المستخدمين لفروعهم وفرقهم؛ إدارة المناطق والفرق لمدير المبيعات (D5)
            // ويضبط المسؤولان السياسات التقنية وحدها؛ التجارية للمدير العام (D2.2)
            [Roles.SystemAdmin] =
            [
                Identity.UsersRead, Identity.UsersManage, Identity.PermissionsGrant,
                Governance.AuditRead, Governance.PoliciesTechnical, Organization.Read,
                Notifications.Messages,
            ],
            [Roles.ItAdmin] =
            [
                Integration.Manage, Integration.ClientsManage, Integration.SyncRead, Governance.PoliciesTechnical, Notifications.Messages,
            ],
        };

    /// <summary>
    /// أزواج صلاحيات متعارضة لا تُمنح لنفس المستخدم (FR-35: منع الجمع بين صلاحيات متعارضة)، أساسيةً كانت أو إضافية.
    /// معتمدة في مراجعة F1.11 مقابل BR-02: «لا يعتمد المستخدم طلباً أنشأه، ولا يعتمد المندوب تسوية فروق عهدته».
    /// </summary>
    public static readonly IReadOnlyList<(string First, string Second)> ConflictingPairs =
    [
        // فروق عهدة المندوب: بضاعة سيارته، ونقده ومخزونه في الإغلاق، وعهده النقدية والأصول
        (Inventory.CountPerform, Inventory.AdjustmentApprove),
        (Field.Execute, Field.ClosingApprove),
        (Field.CustodyRequest, Field.CustodyManage),

        // أطراف التحويل لا يعتمدون فروقه (D5.8): من يصرف أو يحمّل أو يستلم
        (Inventory.ReceiptConfirm, Inventory.VarianceApprove),
        (Inventory.TransferExecute, Inventory.VarianceApprove),
        (Inventory.LoadingExecute, Inventory.VarianceApprove),

        // البائع لا يعتمد تجاوزات بيعه (BR-06)، ولا يلغي أثر بيعه بإشعار دائن يُنقص دين العميل دون إرجاع بضاعة
        (Sales.InvoiceCreate, Governance.ApprovalsDecide),
        (Sales.InvoiceCreate, Sales.CreditNoteIssue),
    ];

    /// <summary>
    /// صلاحيات التحكم في الوصول نفسه: لا تُمنح «صلاحية إضافية» لأحد، وتبقى لأدوارها الأساسية فقط (ADR-0006).
    /// منح الصلاحيات، وإدارة المستخدمين (تعيين الأدوار والنطاق)، وإصدار مفاتيح عملاء الـ API؛ فمن مُنح إحداها
    /// يستطيع أن يوسّع وصوله أو وصول غيره بلا حدود.
    /// </summary>
    public static readonly IReadOnlySet<string> NonGrantable = new HashSet<string>(StringComparer.Ordinal)
    {
        Identity.PermissionsGrant,
        Identity.UsersManage,
        Integration.ClientsManage,
    };

    private static readonly HashSet<string> KnownCodes = All.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);

    /// <summary>هل الرمز صلاحية معرّفة في الفهرس الحالي.</summary>
    public static bool IsKnown(string permission) => KnownCodes.Contains(permission);

    /// <summary>صلاحيات الوحدات التجارية التي يُمنع منحها للأدوار الإدارية (BR-03).</summary>
    public static bool IsCommercial(string permission) =>
        !permission.StartsWith("identity.", StringComparison.Ordinal)
        && !permission.StartsWith("integration.", StringComparison.Ordinal)
        && (!permission.StartsWith("org.", StringComparison.Ordinal) || permission is Organization.TeamsAssign or Organization.Manage)
        && permission is not Notifications.Messages
        && permission is not Governance.AuditRead and not Governance.PoliciesTechnical;
}
