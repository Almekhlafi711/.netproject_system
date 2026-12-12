using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Domain;
using SmartRep.Sales.Domain.Invoices;

namespace SmartRep.Sales.Application.Shared;

/// <summary>
/// أقفال المبيعات (قفل تطبيق حصري في SQL Server، مملوك لمعاملة العملية): ائتمان العميل ثم سيارة المندوب، <b>بهذا الترتيب
/// دائماً</b> في البيع وفي تنفيذ الاعتماد، فلا يتعارض الطرفان بقفل متبادل. الأسماء معلنة فيمسكها الاختبار ليثبت التداخل.
/// </summary>
public static class SalesLocks
{
    public static string Credit(Guid customerId) => $"sales.credit:{customerId:N}";

    public static string Van(Guid repId) => $"sales.van:{repId:N}";

    /// <summary>يأخذ قفل الائتمان (للآجل) ثم قفل السيارة.</summary>
    public static async Task AcquireAsync(ISalesUnitOfWork uow, Guid customerId, Guid repId, PaymentType payment, CancellationToken cancellationToken)
    {
        if (payment == PaymentType.Credit)
        {
            await uow.LockAsync(Credit(customerId), cancellationToken);
        }

        await uow.LockAsync(Van(repId), cancellationToken);
    }
}
