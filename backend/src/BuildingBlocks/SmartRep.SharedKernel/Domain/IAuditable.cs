namespace SmartRep.SharedKernel.Domain;

/// <summary>
/// كيان يُسجَّل عليه من أنشأه ومن عدّله ومتى. تُملأ القيم تلقائياً في Interceptor عند الحفظ،
/// فلا يحتاج المطور إلى تذكّرها في كل عملية.
/// </summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }

    Guid? CreatedBy { get; set; }

    DateTime? ModifiedAtUtc { get; set; }

    Guid? ModifiedBy { get; set; }
}
