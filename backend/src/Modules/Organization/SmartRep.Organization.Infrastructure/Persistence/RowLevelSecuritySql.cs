namespace SmartRep.Organization.Infrastructure.Persistence;

/// <summary>
/// سياسة Row-Level Security على جدول الفروع: خط الدفاع الثاني لنطاق البيانات (NFR-06).
/// تُطبَّق داخل SQL Server نفسه، فتمنع الصفوف خارج النطاق حتى لو نُسي مرشح EF Core أو كُتب SQL خام.
///
/// القيم تأتي من SESSION_CONTEXT الذي يضبطه SessionContextInterceptor مع كل اتصال.
/// - عدم وجود مستخدم (user_id فارغ) = عملية نظام (الزرع، الخدمات الخلفية): مسموح، لأن الطلبات
///   القادمة من المستخدمين تكون دائماً مصادقة ومعها user_id.
/// - نطاق الشركة (5) والنطاق الإداري (0): كل فروع الشركة.
/// - غيرهما: الفرع المحدد في التوكن فقط.
/// </summary>
internal static class RowLevelSecuritySql
{
    public const string Create = """
        CREATE FUNCTION org.fn_BranchScope(@CompanyId uniqueidentifier, @BranchId uniqueidentifier)
        RETURNS TABLE
        WITH SCHEMABINDING
        AS
        RETURN
            SELECT 1 AS Allowed
            WHERE CAST(SESSION_CONTEXT(N'user_id') AS uniqueidentifier) IS NULL
               OR (
                    @CompanyId = CAST(SESSION_CONTEXT(N'company_id') AS uniqueidentifier)
                    AND (
                        CAST(SESSION_CONTEXT(N'scope_level') AS int) IN (0, 5)
                        OR @BranchId = CAST(SESSION_CONTEXT(N'branch_id') AS uniqueidentifier)
                    )
               );
        """;

    public const string CreatePolicy = """
        CREATE SECURITY POLICY org.BranchScopePolicy
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, Id) ON org.Branches,
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Territories,
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Teams
            WITH (STATE = ON);
        """;

    /// <summary>
    /// G6 (الوحدة 1): السياسة نفسها بقيود كتابة كذلك (BLOCK AFTER INSERT/UPDATE)، فلا يُكتب في القاعدة صف خارج نطاق
    /// المستخدم حتى لو أخطأ التطبيق. المزامنة والزرع بلا مستخدم فتمرّان كما في القراءة.
    /// </summary>
    public const string CreatePolicyWithBlock = """
        CREATE SECURITY POLICY org.BranchScopePolicy
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, Id) ON org.Branches,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, Id) ON org.Branches AFTER INSERT,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, Id) ON org.Branches AFTER UPDATE,
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Territories,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Territories AFTER INSERT,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Territories AFTER UPDATE,
            ADD FILTER PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Teams,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Teams AFTER INSERT,
            ADD BLOCK PREDICATE org.fn_BranchScope(CompanyId, BranchId) ON org.Teams AFTER UPDATE
            WITH (STATE = ON);
        """;

    public const string DropPolicy = "DROP SECURITY POLICY IF EXISTS org.BranchScopePolicy;";

    public const string Drop = """
        DROP SECURITY POLICY IF EXISTS org.BranchScopePolicy;
        DROP FUNCTION IF EXISTS org.fn_BranchScope;
        """;
}
