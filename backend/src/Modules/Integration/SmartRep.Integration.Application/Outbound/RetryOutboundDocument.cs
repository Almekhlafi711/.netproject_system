using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Outbound;

/// <summary>
/// إعادة إرسال مستند مرفوض أو متوقف بعد معالجة سببه (تصحيح بيانات في نظام الشركة، أو عودته للعمل). يُرسل بالمعرّف
/// نفسه، فإن كان قد قُبل هناك فعلاً يعود المرجع نفسه ولا يُرحَّل مرتين.
/// </summary>
public sealed record RetryOutboundDocumentCommand(Guid Id) : ICommand;

internal sealed class RetryOutboundDocumentHandler(IIntegrationDbContext db, ICurrentUser user, TimeProvider time)
    : ICommandHandler<RetryOutboundDocumentCommand>
{
    public async Task<Result> Handle(RetryOutboundDocumentCommand command, CancellationToken cancellationToken)
    {
        var companyId = user.Scope.CompanyId ?? Guid.Empty;
        var document = await db.OutboundDocuments.FirstOrDefaultAsync(d => d.Id == command.Id && d.CompanyId == companyId, cancellationToken);
        if (document is null)
        {
            return Result.Failure(IntegrationErrors.OutboundNotFound);
        }

        var retried = document.Retry(time.GetUtcNow().UtcDateTime);
        if (retried.IsFailure)
        {
            return retried;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
