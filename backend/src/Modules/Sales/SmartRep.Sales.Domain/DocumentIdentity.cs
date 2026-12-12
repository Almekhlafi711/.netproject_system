namespace SmartRep.Sales.Domain;

/// <summary>
/// هوية مستند تجاري يولّده الجهاز (F7.1): <see cref="Id"/> ثابت مع كل إعادة للمستند نفسه، و<see cref="SourceHash"/> بصمة
/// محتواه كما أُرسل أول مرة. للفاتورة وسند القبض والمرتجع.
/// </summary>
public sealed record DocumentIdentity(Guid Id, string SourceHash);
