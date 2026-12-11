namespace SmartRep.Inventory.Application.Abstractions;

/// <summary>
/// كتابة الرصيد (F5.4): العملية كلها في معاملة واحدة، فالرقم الرسمي والحركات والرصيد تُحفظ معاً أو لا يُحفظ شيء. وإن
/// عدّل طلب آخر سطر الرصيد نفسه بين القراءة والحفظ (أو أنشأه في اللحظة نفسها)، تُعاد العملية كاملة بآخر رصيد مثبت حتى
/// ثلاث مرات، فتنجح أو تُرفض برصيد غير كافٍ، لا بتعارض (409).
/// </summary>
public interface IStockWrites
{
    Task<TResult> RunAsync<TResult>(Func<Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : SmartRep.SharedKernel.Results.Result;
}
