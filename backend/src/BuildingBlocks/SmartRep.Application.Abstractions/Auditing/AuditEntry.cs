namespace SmartRep.Application.Abstractions.Auditing;

/// <summary>
/// سطر في سجل التدقيق (FR-37): من فعل ماذا، ومتى، وما القيم قبل التغيير وبعده.
///
/// يُكتب داخل نفس معاملة التغيير الأصلي، فلا يمكن أن يحدث تغيير بلا أثر في السجل.
/// الجدول في قاعدة البيانات من نوع SQL Server Ledger (للإضافة فقط)، فلا يمكن تعديل أو حذف
/// أي سطر منه حتى من مدير القاعدة، وأي محاولة عبث تُكشف بالتحقق من سلسلة التجزئة.
/// </summary>
public sealed class AuditEntry
{
    public Guid Id { get; init; }

    /// <summary>وقت التغيير (UTC).</summary>
    public DateTime TimestampUtc { get; init; }

    public Guid? UserId { get; init; }

    public string? UserName { get; init; }

    /// <summary>Insert / Update / Delete / SoftDelete / BulkDelete (<see cref="AuditActions"/>).</summary>
    public required string Action { get; init; }

    /// <summary>الوحدة صاحبة السجل (schema)، مثل org أو sales.</summary>
    public required string Module { get; init; }

    /// <summary>نوع الكيان الذي تغيّر.</summary>
    public required string EntityType { get; init; }

    /// <summary>معرّف السجل الذي تغيّر.</summary>
    public required string EntityId { get; init; }

    /// <summary>
    /// نوع الجذر الذي يتبعه السجل (القائمة لسطر سعرها، والدور لصلاحيته)، أو نوعه نفسه إن كان جذراً. به يُسأل السجل
    /// «ما الذي تغيّر في هذه القائمة» بأسطرها. فارغ في السطور السابقة لـ F3.12 وفي العمليات الجماعية.
    /// </summary>
    public string? RootEntityType { get; init; }

    /// <summary>معرّف الجذر.</summary>
    public string? RootEntityId { get; init; }

    /// <summary>القيم قبل التغيير بصيغة JSON (فارغة عند الإضافة).</summary>
    public string? OldValues { get; init; }

    /// <summary>القيم بعد التغيير بصيغة JSON (فارغة عند الحذف).</summary>
    public string? NewValues { get; init; }

    /// <summary>أسماء الأعمدة التي تغيرت فعلاً، مفصولة بفواصل.</summary>
    public string? ChangedColumns { get; init; }

    /// <summary>معرّف الطلب لربط سطر التدقيق بسجلات الخادم (Logs) لنفس العملية.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>عنوان IP للطلب الذي أحدث التغيير.</summary>
    public string? IpAddress { get; init; }
}
