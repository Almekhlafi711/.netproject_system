using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Infrastructure.Common.Persistence.Interceptors;

/// <summary>
/// خط الدفاع الثاني لنطاق البيانات (NFR-06).
///
/// خط الدفاع الأول هو مرشحات EF Core في الكود. لكن لو نسي مطور المرشح في استعلام ما،
/// أو كُتب استعلام SQL خام، تبقى البيانات محمية: عند فتح كل اتصال نضع هوية المستخدم ونطاقه
/// في SESSION_CONTEXT، وسياسات Row-Level Security داخل SQL Server نفسها تقرأ هذه القيم
/// وتمنع أي صف خارج النطاق، مهما كان مصدر الاستعلام.
/// </summary>
public sealed class SessionContextInterceptor(ICurrentUser currentUser) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var scope = currentUser.IsAuthenticated ? currentUser.Scope : DataScope.Empty;

        var command = connection.CreateCommand();

        // القيم تمر كمعاملات (Parameters) لا كنص مدمج، فلا مجال لحقن SQL.
        // لا نستخدم @read_only لأن الاتصالات تُعاد من الـ Pool لمستخدمين آخرين، ونحتاج لإعادة ضبطها مع كل فتح.
        command.CommandText = """
            EXEC sp_set_session_context @key = N'user_id',     @value = @userId;
            EXEC sp_set_session_context @key = N'scope_level', @value = @level;
            EXEC sp_set_session_context @key = N'company_id',  @value = @companyId;
            EXEC sp_set_session_context @key = N'branch_id',   @value = @branchId;
            EXEC sp_set_session_context @key = N'team_id',     @value = @teamId;
            """;

        AddParameter(command, "@userId", scope.UserId);
        AddParameter(command, "@level", (int)scope.Level);
        AddParameter(command, "@companyId", scope.CompanyId);
        AddParameter(command, "@branchId", scope.BranchId);
        AddParameter(command, "@teamId", scope.TeamId);
        return command;
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
