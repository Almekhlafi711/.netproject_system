using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// كل مسارات المزامنة الواردة من أنظمة الشركة، في مكان واحد بترتيب اعتمادياتها. تُضاف المسارات هنا مع كل وحدة في
/// مرورنا عليها (docs/plan)، على خطوتين:
///  1. في <see cref="Contract"/>: سجل العقد في <c>Application.Abstractions/Integration/Contracts</c> (يرث
///     <c>ExternalRecord</c>) ومورده في محاكي أنظمة الشركة. فيُثبت العقد باختبارات التوافق والعقد المنشور قبل أن تُبنى
///     النسخة.
///  2. في <see cref="All"/>: مع منفّذ <c>IReplicaApplier</c> في الوحدة المالكة. المسار هنا يُجدوَل آلياً، ويظهر في لوحة
///     التكامل، ويُشغَّل يدوياً بصلاحية إدارة التكامل.
/// </summary>
public static class SyncFeedCatalog
{
    /// <summary>
    /// فواصل الترتيب: كل مجموعة تعتمد على ما قبلها، والفراغات بين الأرقام لإضافة مسارات دون إعادة الترقيم.
    /// </summary>
    public static class Order
    {
        public const int Organization = 100;
        public const int People = 200;
        public const int Products = 300;
        public const int Prices = 400;
        public const int Parties = 500;
        public const int Stock = 600;
        public const int Receivables = 700;
        public const int Analytics = 800;
    }

    /// <summary>أسماء المسارات الثابتة (مفاتيح الحالة والسجل والمهام).</summary>
    public static class Names
    {
        public const string Company = "accounting.company";
        public const string Branches = "accounting.branches";
        public const string ProductCategories = "inventory.categories";
        public const string Products = "inventory.products";
        public const string PriceLists = "sales.pricelists";
        public const string Customers = "crm.customers";
        public const string Partners = "crm.partners";
        public const string Receivables = "accounting.receivables";
    }

    /// <summary>
    /// الوحدة 1 (ADR-0007): ملف الشركة ثم الفروع من مجال المحاسبة في الـ ERP، يومياً (02:00 و02:10 UTC = 05:00 و05:10 بتوقيت
    /// اليمن). سبرنت 3 (ADR-0009): الفئات والأصناف من مجال المخزون، وقوائم الأسعار من المبيعات، والعملاء من مجال العملاء
    /// (بعد الفروع والأسعار التي يُربطون بها برموزها)، كل 15 دقيقة بترتيب اعتمادياتها (دقيقة بين كل مسار والذي يليه). سبرنت 7
    /// (F7.5، D7.3): أرصدة ذمم العملاء من المحاسبة بعد العملاء، احتياطاً للرصيد اللحظي. وكلها عند الطلب من لوحة التكامل.
    /// </summary>
    public static IReadOnlyList<SyncFeedDefinition> All { get; } =
    [
        new SyncFeedDefinition<CompanyRecord>(Names.Company, SourceSystems.Accounting, "company", Order.Organization, "0 2 * * *"),
        new SyncFeedDefinition<BranchRecord>(Names.Branches, SourceSystems.Accounting, "branches", Order.Organization + 10, "10 2 * * *"),
        new SyncFeedDefinition<ProductCategoryRecord>(Names.ProductCategories, SourceSystems.Inventory, "product-categories", Order.Products, "0/15 * * * *"),
        new SyncFeedDefinition<ProductRecord>(Names.Products, SourceSystems.Inventory, "products", Order.Products + 10, "1/15 * * * *"),
        new SyncFeedDefinition<PriceListRecord>(Names.PriceLists, SourceSystems.Sales, "price-lists", Order.Prices, "2/15 * * * *"),
        new SyncFeedDefinition<CustomerRecord>(Names.Customers, SourceSystems.Crm, "customers", Order.Parties, "3/15 * * * *"),
        new SyncFeedDefinition<ReceivableRecord>(Names.Receivables, SourceSystems.Accounting, "receivables", Order.Receivables, "5/15 * * * *"),
    ];

    /// <summary>
    /// الموزعون والوكلاء من مجال العملاء، كل 15 دقيقة بعد العملاء. في العقد الآن (F3.2)، وينتقلون إلى <see cref="All"/> مع
    /// نسختهم (F3.8).
    /// </summary>
    private static readonly SyncFeedDefinition[] AwaitingReplica =
    [
        new SyncFeedDefinition<PartnerRecord>(Names.Partners, SourceSystems.Crm, "partners", Order.Parties + 10, "4/15 * * * *"),
    ];

    /// <summary>
    /// كل موارد القراءة في عقد v1: ما يُطبَّق منها (<see cref="All"/>) وما ينتظر نسخة وحدته. عليها كلها تجري اختبارات التوافق
    /// والعقد المنشور.
    /// </summary>
    public static IReadOnlyList<SyncFeedDefinition> Contract { get; } = [.. All, .. AwaitingReplica];
}
