using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Security;
using SmartRep.SharedKernel.Primitives;

namespace SmartRep.Infrastructure.Common.Persistence.Auditing;

/// <summary>
/// يكتب سطور التدقيق كلها بالطريقة نفسها: من نفّذ (المستخدم، أو المنفّذ المفروض على النطاق كالمزامنة، أو «system»)،
/// ومتى، ومن أي طلب وعنوان. يستعمله المعترض لكل تغيير، والعمليات الجماعية لسطرها الصريح.
/// </summary>
public sealed class AuditTrail(
    ICurrentUser currentUser,
    AuditActor actor,
    TimeProvider timeProvider,
    IHttpContextAccessor httpContextAccessor) : IAuditTrail
{
    // نحفظ النص العربي مقروءاً في السجل (الافتراضي يحوّله إلى رموز هروب)، مع إبقاء ترميز رموز HTML الخطرة
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public AuditEntry Bulk(string module, string entityType, string action, IReadOnlyDictionary<string, object?> details) =>
        Create(action, module, entityType, "*", root: null, oldValues: null, newValues: details, changedColumns: null);

    internal AuditEntry Create(
        string action,
        string module,
        string entityType,
        string entityId,
        (string Type, string Id)? root,
        IReadOnlyDictionary<string, object?>? oldValues,
        IReadOnlyDictionary<string, object?>? newValues,
        string? changedColumns)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var (userId, userName) = Actor();
        return new AuditEntry
        {
            Id = SequentialGuid.New(),
            TimestampUtc = timeProvider.GetUtcNow().UtcDateTime,
            UserId = userId,
            UserName = userName,
            Action = action,
            Module = module,
            EntityType = entityType,
            EntityId = entityId,
            RootEntityType = root?.Type,
            RootEntityId = root?.Id,
            OldValues = oldValues is null or { Count: 0 } ? null : JsonSerializer.Serialize(oldValues, JsonOptions),
            NewValues = newValues is null or { Count: 0 } ? null : JsonSerializer.Serialize(newValues, JsonOptions),
            ChangedColumns = changedColumns,
            CorrelationId = httpContext?.TraceIdentifier,
            IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString(),
        };
    }

    /// <summary>المنفّذ المفروض على النطاق أولاً (بلا معرّف مستخدم)، ثم المستخدم الحالي، ثم «system».</summary>
    private (Guid? UserId, string UserName) Actor() =>
        actor.Override is { } name ? (null, name)
        : currentUser.IsAuthenticated ? (currentUser.Scope.UserId, currentUser.FullName ?? AuditActor.System)
        : (currentUser.Scope.UserId, AuditActor.System);
}
