using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Alerts;
using SmartRep.Field.Domain.Trips;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Shared;

/// <summary>
/// الوقت المحلي للشركة (اليمن UTC+3). «اليوم» و«موعد الزيارة» أوقات محلية، والتخزين UTC.
/// </summary>
public static class BusinessClock
{
    private static readonly TimeZoneInfo Zone = Find();

    private static TimeZoneInfo Find()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("Yemen", TimeSpan.FromHours(3), "Yemen", "Yemen");
        }
    }

    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(Local(time.GetUtcNow().UtcDateTime));
}

/// <summary>المستخدم الحالي كمندوب ميداني، والمناديب ضمن نطاق المشرف.</summary>
public sealed class FieldAccess(ICurrentUser currentUser, IUserDirectory users)
{
    public Result<RepRef> Me()
    {
        var scope = currentUser.Scope;
        if (!currentUser.Roles.Contains(Roles.SalesRep) || scope.CompanyId is not { } companyId || scope.BranchId is not { } branchId)
        {
            return FieldErrors.NotARep;
        }

        return new RepRef(currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—", companyId, branchId, scope.TeamId);
    }

    public (Guid Id, string Name) Viewer => (currentUser.UserId, currentUser.FullName ?? currentUser.UserName ?? "—");

    public async Task<IReadOnlyList<DirectoryUser>> RepsInScopeAsync(CancellationToken cancellationToken)
    {
        var scope = currentUser.Scope;
        if (scope.CompanyId is not { } companyId)
        {
            return [];
        }

        return (await users.GetCompanyUsersAsync(companyId, cancellationToken))
            .Where(u => u.IsActive && u.Roles.Contains(Roles.SalesRep))
            .Where(u => scope.Level switch
            {
                ScopeLevel.Company => true,
                ScopeLevel.Branch => u.BranchId == scope.BranchId,
                ScopeLevel.Team => u.TeamId == scope.TeamId,
                ScopeLevel.Own => u.Id == scope.UserId,
                _ => false,
            })
            .OrderBy(u => u.FullName)
            .ToList();
    }
}

internal static class AlertMapping
{
    public static AlertResponse ToResponse(FieldAlert a) => new(
        a.Id, a.Type.ToString(), a.Severity.ToString(), a.Message, a.RepId, a.RepName, a.TripId, a.CustomerId,
        a.Latitude, a.Longitude, a.OccurredAtUtc, a.AcknowledgedAtUtc is not null, a.AcknowledgedByName);

    public static TeamAddress Address(Trip t) => new(t.CompanyId, t.BranchId, t.TeamId);

    public static TeamAddress Address(RepRef r) => new(r.CompanyId, r.BranchId, r.TeamId);
}
