using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Audit;

// مراجعة سجل التدقيق (FR-37 / UC-28) بفلاتر: الوحدة، نوع الكيان، السجل، الجذر (القائمة بأسطرها، F3.12)، المستخدم، الفترة.

public sealed record AuditLogResponse(
    Guid Id,
    DateTime TimestampUtc,
    Guid? UserId,
    string? UserName,
    string Action,
    string Module,
    string EntityType,
    string EntityId,
    string? RootEntityType,
    string? RootEntityId,
    string? OldValues,
    string? NewValues,
    string? ChangedColumns,
    string? CorrelationId,
    string? IpAddress);

public sealed record GetAuditLogsQuery(
    PageRequest Page,
    string? Module,
    string? EntityType,
    string? EntityId,
    Guid? UserId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string? RootEntityType = null,
    string? RootEntityId = null) : IQuery<PagedResult<AuditLogResponse>>;

internal sealed class GetAuditLogsHandler(IGovernanceDbContext db)
    : IQueryHandler<GetAuditLogsQuery, PagedResult<AuditLogResponse>>
{
    public async Task<Result<PagedResult<AuditLogResponse>>> Handle(GetAuditLogsQuery query, CancellationToken cancellationToken)
    {
        var logs = db.AuditEntries.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Module))
        {
            logs = logs.Where(a => a.Module == query.Module);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            logs = logs.Where(a => a.EntityType == query.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityId))
        {
            logs = logs.Where(a => a.EntityId == query.EntityId);
        }

        if (!string.IsNullOrWhiteSpace(query.RootEntityType))
        {
            logs = logs.Where(a => a.RootEntityType == query.RootEntityType);
        }

        if (!string.IsNullOrWhiteSpace(query.RootEntityId))
        {
            logs = logs.Where(a => a.RootEntityId == query.RootEntityId);
        }

        if (query.UserId is { } userId)
        {
            logs = logs.Where(a => a.UserId == userId);
        }

        if (query.FromUtc is { } from)
        {
            logs = logs.Where(a => a.TimestampUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            logs = logs.Where(a => a.TimestampUtc < to);
        }

        var total = await logs.CountAsync(cancellationToken);
        var items = await logs
            .OrderByDescending(a => a.TimestampUtc)
            .Skip(query.Page.Skip)
            .Take(query.Page.SafePageSize)
            .Select(a => new AuditLogResponse(
                a.Id, a.TimestampUtc, a.UserId, a.UserName, a.Action, a.Module, a.EntityType, a.EntityId,
                a.RootEntityType, a.RootEntityId, a.OldValues, a.NewValues, a.ChangedColumns, a.CorrelationId, a.IpAddress))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogResponse>(items, query.Page.SafePage, query.Page.SafePageSize, total);
    }
}
