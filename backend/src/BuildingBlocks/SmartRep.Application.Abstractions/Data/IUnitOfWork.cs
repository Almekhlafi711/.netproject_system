namespace SmartRep.Application.Abstractions.Data;

/// <summary>
/// وحدة العمل: حفظ كل تغييرات الطلب الواحد في معاملة واحدة (NFR-07: تكتمل كلها أو لا تُنفَّذ).
/// كل وحدة (Module) تعرّف واجهتها الخاصة التي ترث هذه، حتى لا تحفظ وحدةٌ بيانات وحدة أخرى.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
