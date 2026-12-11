namespace SmartRep.Inventory.Application.Abstractions;

/// <summary>أرقام مستندات المخزون الرسمية (مثل TRF-HQ-2026-000012) من الخادم.</summary>
public interface IDocumentNumbers
{
    Task<string> NextAsync(string documentType, Guid branchId, CancellationToken cancellationToken);
}
