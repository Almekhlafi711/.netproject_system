using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.Erp;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Clients;

// ============================================================================
// ما يراه العميل الخارجي (السحب): دفعات الأيام المغلقة فقط — الدفعة لا تُبنى إلا ليوم منقضٍ (BR-21) — بأسطرها كما
// حُفظت، وتأكيد ترحيلها بمرجع قيد ERP مرة واحدة. الشركة تأتي من مفتاح العميل لا من الطلب، فلا يرى غير دفعات شركته.
// ============================================================================

public sealed record ExternalBatchSummary(
    Guid Id, string BranchCode, DateOnly BusinessDate, string Status, int Lines, decimal InvoicesTotal, decimal ReceiptsTotal, decimal ReturnsTotal,
    string? ErpReference, DateTime? PostedAtUtc);

public sealed record ListExternalBatchesQuery(Guid CompanyId, DateOnly? Since, string? Status, int Take = 100) : IQuery<IReadOnlyList<ExternalBatchSummary>>;

internal sealed class ListExternalBatchesHandler(IIntegrationDbContext db) : IQueryHandler<ListExternalBatchesQuery, IReadOnlyList<ExternalBatchSummary>>
{
    public async Task<Result<IReadOnlyList<ExternalBatchSummary>>> Handle(ListExternalBatchesQuery query, CancellationToken cancellationToken)
    {
        var batches = db.Batches.AsNoTracking().Where(b => b.CompanyId == query.CompanyId);
        if (query.Since is { } since)
        {
            batches = batches.Where(b => b.BusinessDate >= since);
        }

        if (Enum.TryParse<ExportStatus>(query.Status, ignoreCase: true, out var status))
        {
            batches = batches.Where(b => b.Status == status);
        }

        var list = await batches.OrderBy(b => b.BusinessDate).ThenBy(b => b.BranchCode).Take(Math.Clamp(query.Take, 1, 500))
            .Select(b => new ExternalBatchSummary(
                b.Id, b.BranchCode, b.BusinessDate, b.Status.ToString(), b.Lines, b.InvoicesTotal, b.ReceiptsTotal, b.ReturnsTotal, b.ErpReference, b.PostedAtUtc))
            .ToListAsync(cancellationToken);
        return list;
    }
}

public sealed record ExternalBatch(Guid Id, string BranchCode, DateOnly BusinessDate, string Status, string? ErpReference, IReadOnlyList<ErpBatchLine> Lines);

public sealed record GetExternalBatchQuery(Guid CompanyId, Guid Id) : IQuery<ExternalBatch>;

internal sealed class GetExternalBatchHandler(IIntegrationDbContext db) : IQueryHandler<GetExternalBatchQuery, ExternalBatch>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<ExternalBatch>> Handle(GetExternalBatchQuery query, CancellationToken cancellationToken)
    {
        var batch = await db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == query.Id && b.CompanyId == query.CompanyId, cancellationToken);
        if (batch is null)
        {
            return IntegrationErrors.BatchNotFound;
        }

        var lines = JsonSerializer.Deserialize<List<ErpBatchLine>>(batch.LinesJson, Json) ?? [];
        return new ExternalBatch(batch.Id, batch.BranchCode, batch.BusinessDate, batch.Status.ToString(), batch.ErpReference, lines);
    }
}

public sealed record AcknowledgeResult(Guid Id, string Status, string ErpReference, bool AlreadyPosted);

public sealed record AcknowledgeBatchCommand(Guid CompanyId, string ClientName, Guid Id, string ErpReference) : ICommand<AcknowledgeResult>;

internal sealed class AcknowledgeBatchValidator : AbstractValidator<AcknowledgeBatchCommand>
{
    public AcknowledgeBatchValidator() =>
        RuleFor(c => c.ErpReference).NotEmpty().WithMessage("مرجع القيد في ERP مطلوب.").MaximumLength(60);
}

internal sealed class AcknowledgeBatchHandler(IIntegrationDbContext db, TimeProvider time) : ICommandHandler<AcknowledgeBatchCommand, AcknowledgeResult>
{
    public async Task<Result<AcknowledgeResult>> Handle(AcknowledgeBatchCommand command, CancellationToken cancellationToken)
    {
        var batch = await db.Batches.FirstOrDefaultAsync(b => b.Id == command.Id && b.CompanyId == command.CompanyId, cancellationToken);
        if (batch is null)
        {
            return IntegrationErrors.BatchNotFound;
        }

        // تأكيد مكرر (إعادة الطلب بعد انقطاع، أو دفعة رحّلها الدفع الليلي) يعيد المرجع الأول ولا يُرحّل مرتين (BR-21)
        var acknowledged = batch.Acknowledge(command.ErpReference.Trim(), command.ClientName, time.GetUtcNow().UtcDateTime);
        if (acknowledged)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // تأكيدان متزامنان: الحالة رمز تزامن، فيفوز الأول ويُعاد مرجعه للثاني
                var current = await db.Batches.AsNoTracking().FirstAsync(b => b.Id == batch.Id, cancellationToken);
                return new AcknowledgeResult(current.Id, current.Status.ToString(), current.ErpReference ?? string.Empty, true);
            }
        }

        return new AcknowledgeResult(batch.Id, batch.Status.ToString(), batch.ErpReference!, !acknowledged);
    }
}
