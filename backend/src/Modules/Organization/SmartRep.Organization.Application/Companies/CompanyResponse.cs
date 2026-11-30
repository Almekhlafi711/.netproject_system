namespace SmartRep.Organization.Application.Companies;

/// <summary>
/// ملف الشركة: نسخة قراءة من مجال المحاسبة في الـ ERP (ADR-0007)، لا يعدّلها أحد في المنصة. <see cref="SyncedAtUtc"/>
/// الفارغ = لم تتم المزامنة الأولى بعد (الاسم مؤقت من التثبيت).
/// </summary>
public sealed record CompanyResponse(Guid Id, string Code, string Name, string? TaxNumber, bool IsActive, string? SourceSystem, DateTime? SyncedAtUtc);
