using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Application.Sync;

/// <summary>
/// كل مسارات المزامنة الواردة من أنظمة الشركة، في مكان واحد بترتيب اعتمادياتها. تُضاف المسارات هنا مع كل وحدة في
/// مرورنا عليها (docs/plan)، ومع كل مسار:
///  1. سجل العقد في <c>Application.Abstractions/Integration/Contracts</c> (يرث <c>ExternalRecord</c>).
///  2. مورده في محاكي أنظمة الشركة.
///  3. منفّذ <c>IReplicaApplier</c> في الوحدة المالكة.
/// المسار المعرّف هنا يُجدوَل آلياً، ويظهر في لوحة التكامل، ويُشغَّل يدوياً بصلاحية إدارة التكامل.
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
        public const string Salespersons = "sales.salespersons";
    }

    /// <summary>
    /// الوحدة 1 (ADR-0007): ملف الشركة ثم الفروع من مجال المحاسبة في الـ ERP، يومياً (02:00 و02:10 UTC = 05:00 و05:10 بتوقيت
    /// اليمن) وعند الطلب من لوحة التكامل.
    /// </summary>
    public static IReadOnlyList<SyncFeedDefinition> All { get; } =
    [
        new SyncFeedDefinition<CompanyRecord>(Names.Company, SourceSystems.Accounting, "company", Order.Organization, "0 2 * * *"),
        new SyncFeedDefinition<BranchRecord>(Names.Branches, SourceSystems.Accounting, "branches", Order.Organization + 10, "10 2 * * *"),

        // الوحدة 2: مندوبو المبيعات برموزهم من مجال المبيعات، كل 15 دقيقة (بعد الفروع، فلكل مندوب فرع)
        new SyncFeedDefinition<SalespersonRecord>(Names.Salespersons, SourceSystems.Sales, "salespersons", Order.People, "*/15 * * * *"),
    ];
}
