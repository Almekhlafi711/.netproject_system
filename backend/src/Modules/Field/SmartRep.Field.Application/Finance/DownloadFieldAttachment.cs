using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// تنزيل المرفقات (ضمن نطاق المستخدم)

public enum FieldAttachmentKind
{
    Expense = 0,
    CustodyDelivery = 1,
    CustodySettlement = 2,
}

public sealed record DownloadFieldAttachmentQuery(FieldAttachmentKind Kind, Guid Id) : IQuery<FieldDownload>;

internal sealed class DownloadFieldAttachmentHandler(IFieldDbContext db, IFileStorage storage) : IQueryHandler<DownloadFieldAttachmentQuery, FieldDownload>
{
    public async Task<Result<FieldDownload>> Handle(DownloadFieldAttachmentQuery query, CancellationToken cancellationToken)
    {
        Attachment? attachment = query.Kind switch
        {
            FieldAttachmentKind.Expense => await db.Expenses.AsNoTracking().Where(e => e.Id == query.Id).Select(e => e.Attachment).FirstOrDefaultAsync(cancellationToken),
            FieldAttachmentKind.CustodyDelivery => await db.Custodies.AsNoTracking().Where(c => c.Id == query.Id).Select(c => c.DeliveryAttachment).FirstOrDefaultAsync(cancellationToken),
            _ => await db.Custodies.AsNoTracking().Where(c => c.Id == query.Id).Select(c => c.SettlementAttachment).FirstOrDefaultAsync(cancellationToken),
        };
        if (attachment is null)
        {
            return FieldErrors.ExpenseNotFound;
        }

        var stream = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        return stream is null ? FieldErrors.ExpenseNotFound : new FieldDownload(stream, attachment.FileName, attachment.ContentType);
    }
}
