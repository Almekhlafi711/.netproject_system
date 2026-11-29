namespace SmartRep.Customers.Infrastructure.Persistence;

/// <summary>
/// Row-Level Security على جداول العملاء: خط الدفاع الثاني لنطاق البيانات (NFR-06)، داخل SQL Server نفسه.
/// على مستوى الفرع (أدق من ذلك — الفريق والمندوب — يطبّقه مرشح EF Core):
/// - بلا مستخدم (الزرع والخدمات الخلفية): مسموح.
/// - نطاق الشركة (5): كل عملاء الشركة.
/// - المندوب والمشرف ومدير الفرع (1، 2، 4): فرعهم فقط.
/// - الإداري (0) والمستودع (3): لا شيء، فالعملاء بيانات تجارية (BR-03).
/// </summary>
internal static class RowLevelSecuritySql
{
    public const string Create = """
        CREATE FUNCTION crm.fn_CustomerScope(@CompanyId uniqueidentifier, @BranchId uniqueidentifier)
        RETURNS TABLE
        WITH SCHEMABINDING
        AS
        RETURN
            SELECT 1 AS Allowed
            WHERE CAST(SESSION_CONTEXT(N'user_id') AS uniqueidentifier) IS NULL
               OR (
                    @CompanyId = CAST(SESSION_CONTEXT(N'company_id') AS uniqueidentifier)
                    AND (
                        CAST(SESSION_CONTEXT(N'scope_level') AS int) = 5
                        OR (
                            CAST(SESSION_CONTEXT(N'scope_level') AS int) IN (1, 2, 4)
                            AND @BranchId = CAST(SESSION_CONTEXT(N'branch_id') AS uniqueidentifier)
                        )
                    )
               );
        """;

    public const string CreatePolicy = """
        CREATE SECURITY POLICY crm.CustomerScopePolicy
            ADD FILTER PREDICATE crm.fn_CustomerScope(CompanyId, BranchId) ON crm.Customers,
            ADD FILTER PREDICATE crm.fn_CustomerScope(CompanyId, BranchId) ON crm.TargetCustomers,
            ADD FILTER PREDICATE crm.fn_CustomerScope(CompanyId, BranchId) ON crm.Partners
            WITH (STATE = ON);
        """;

    public const string Drop = """
        DROP SECURITY POLICY IF EXISTS crm.CustomerScopePolicy;
        DROP FUNCTION IF EXISTS crm.fn_CustomerScope;
        """;
}
