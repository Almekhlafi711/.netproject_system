using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Sales.Domain.Credit;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Sales.Application.Abstractions;

/// <summary>جداول وحدة المبيعات. الاستعلامات تمر بمرشح النطاق (المندوب يرى مستنداته، والمشرف فريقه...).</summary>
public interface ISalesDbContext : IUnitOfWork
{
    DbSet<Invoice> Invoices { get; }

    DbSet<InvoiceLine> InvoiceLines { get; }

    DbSet<Receipt> Receipts { get; }

    DbSet<ReceiptAllocation> ReceiptAllocations { get; }

    DbSet<SalesReturn> Returns { get; }

    DbSet<CreditNote> CreditNotes { get; }

    /// <summary>آخر رصيد سُحب لكل عميل من الـ ERP (F7.5).</summary>
    DbSet<CustomerErpBalance> CustomerErpBalances { get; }

    /// <summary>يترك كياناً لم يُحفظ (فشل حفظه) فلا يُعاد حفظه مع ما بعده.</summary>
    void Detach(object entity);
}

/// <summary>
/// وحدة عمل المبيعات: كل ترحيل (فاتورة، سند، مرتجع) يتم في معاملة واحدة تشمل:
/// حجز الرقم الرسمي، وحفظ المستند، وحركات مخزون السيارة (عبر نفس المعاملة)، فلا فجوات في الترقيم (FR-09)
/// ولا فاتورة بلا خصم مخزون.
/// </summary>
public interface ISalesUnitOfWork
{
    /// <summary>
    /// ينفّذ <paramref name="work"/> داخل معاملة مع إعادة المحاولة عند الأخطاء العابرة. يلتزم إن نجح ويتراجع إن فشل.
    /// العمل يجب أن يحمّل وينشئ كل ما يحتاجه داخله (إعادة المحاولة تبدأ بمتتبع نظيف).
    /// </summary>
    Task<Result<T>> InTransactionAsync<T>(Func<DbTransaction, Task<Result<T>>> work, CancellationToken cancellationToken);

    /// <summary>الرقم الرسمي التالي (INV-HQ-2026-000123) داخل المعاملة الجارية.</summary>
    Task<string> NextNumberAsync(string documentType, Guid branchId, CancellationToken cancellationToken);

    /// <summary>
    /// قفل تطبيق حصري باسم <paramref name="resource"/> مملوك للمعاملة الجارية، يُفلت بالتزامها أو إلغائها (F7.4).
    /// </summary>
    Task LockAsync(string resource, CancellationToken cancellationToken);
}
