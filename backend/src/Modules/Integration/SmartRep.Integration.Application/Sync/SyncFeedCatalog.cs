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

    public static IReadOnlyList<SyncFeedDefinition> All { get; } = [];
}
