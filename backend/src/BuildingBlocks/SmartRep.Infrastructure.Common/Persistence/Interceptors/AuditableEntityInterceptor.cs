using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartRep.Application.Abstractions.Auditing;
using SmartRep.Application.Abstractions.Security;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Infrastructure.Common.Persistence.Interceptors;

/// <summary>
/// يعمل قبل كل حفظ، ويؤدي مهمتين حتى لا ينساهما أي مطور:
/// 1) يملأ حقول «أنشأه/عدّله ومتى» تلقائياً.
/// 2) يحوّل أي حذف لكيان قابل للحذف المنطقي إلى تعليم IsDeleted بدل الحذف الفعلي.
/// </summary>
public sealed class AuditableEntityInterceptor(ICurrentUser currentUser, AuditActor actor, TimeProvider timeProvider)
    : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        // من النطاق لا من UserId: العميل الخارجي المصادق بمفتاحه ليس مستخدماً، فيبقى المنفّذ فارغاً بدل استثناء.
        // وما تكتبه المزامنة (منفّذ مفروض على النطاق) لا يُنسب إلى من شغّلها، كما في سجل التدقيق
        var userId = actor.Override is null ? currentUser.Scope.UserId : null;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is ISoftDeletable softDeletable && entry.State == EntityState.Deleted)
            {
                // نُلغي الحذف ونحوّله إلى تعديل يعلّم السجل محذوفاً
                entry.State = EntityState.Modified;
                softDeletable.IsDeleted = true;
                softDeletable.DeletedAtUtc = now;
                softDeletable.DeletedBy = userId;
            }

            if (entry.Entity is not IAuditable auditable)
            {
                continue;
            }

            if (entry.State == EntityState.Added)
            {
                auditable.CreatedAtUtc = now;
                auditable.CreatedBy = userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                auditable.ModifiedAtUtc = now;
                auditable.ModifiedBy = userId;
            }
        }
    }
}
