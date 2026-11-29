using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Erp;

// ============================================================================
// التصدير الدفعي إلى ERP (FR-42، BR-21): لكل فرع ويوم عمل منقضٍ دفعة واحدة بمستنداته المرحّلة (فواتير وسندات قبض
// ومرتجعات). الدفعة تُبنى مرة وتُحفظ بأسطرها ومعرّفها، فإعادة الإرسال بعد انقطاع ترسل المعرّف نفسه ويرد ERP
// «مرحّلة مسبقاً» بدل قيد ثانٍ. تعمل ليلياً، ويستطيع مسؤول التكامل تصدير يوم أو إعادة إرسال المتعثر يدوياً.
// ============================================================================

public sealed record ExportResult(Guid BatchId, DateOnly Date, string BranchCode, string Status, int Lines, string? ErpReference, string? Error, bool AlreadyPosted);

public sealed class ErpExporter(IIntegrationDbContext db, IErpConnector erp, ISalesDirectory sales, IOrganizationDirectory organization, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static DateOnly Yesterday(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3)).AddDays(-1);

    /// <summary>تصدير يوم لكل فروع الشركة (اليوم المنقضي فقط: اليوم الجاري لم يُغلق بعد).</summary>
    public async Task<IReadOnlyList<ExportResult>> ExportDayAsync(Guid companyId, DateOnly date, string by, CancellationToken cancellationToken)
    {
        var results = new List<ExportResult>();
        foreach (var branch in await organization.GetCompanyBranchesAsync(companyId, cancellationToken))
        {
            results.Add(await ExportBranchDayAsync(companyId, branch, date, by, cancellationToken));
        }

        return results;
    }

    private async Task<ExportResult> ExportBranchDayAsync(Guid companyId, DirectoryBranch branch, DateOnly date, string by, CancellationToken cancellationToken)
    {
        var batch = await db.Batches.FirstOrDefaultAsync(b => b.CompanyId == companyId && b.BranchId == branch.Id && b.BusinessDate == date, cancellationToken);
        if (batch is { Status: ExportStatus.Posted })
        {
            return Result(batch, alreadyPosted: true);
        }

        if (batch is null)
        {
            var documents = await sales.GetDayDocumentsAsync(companyId, branch.Id, date, cancellationToken);
            if (documents.Count == 0)
            {
                return new ExportResult(Guid.Empty, date, branch.Code, "Empty", 0, null, "لا مستندات مرحّلة لهذا اليوم", false);
            }

            var lines = documents.Select(d => new ErpBatchLine(d.Type, d.Number, d.AtUtc, d.CustomerCode, d.Amount)).ToList();
            batch = ErpExportBatch.Create(
                companyId, branch.Id, branch.Code, date, documents.Select(d => (d.Type, d.Amount)).ToList(), JsonSerializer.Serialize(lines, Json), by,
                time.GetUtcNow().UtcDateTime);
            db.Batches.Add(batch);
            await db.SaveChangesAsync(cancellationToken);
        }

        await SendAsync(batch, cancellationToken);
        return Result(batch, alreadyPosted: false);
    }

    /// <summary>إرسال (أو إعادة إرسال) دفعة محفوظة بمعرّفها وأسطرها كما هي.</summary>
    public async Task SendAsync(ErpExportBatch batch, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var lines = JsonSerializer.Deserialize<List<ErpBatchLine>>(batch.LinesJson, Json) ?? [];
        try
        {
            var result = await erp.PostBatchAsync(new ErpBatch(batch.Id, batch.BranchCode, batch.BusinessDate, lines), cancellationToken);
            if (result.Accepted && result.ErpReference is { } reference)
            {
                batch.MarkPosted(reference, now);
            }
            else
            {
                batch.MarkRejected(result.Error ?? "رفضها ERP دون سبب", now);
            }
        }
#pragma warning disable CA1031 // انقطاع ERP لا يُفشل التصدير: تبقى الدفعة معلّقة وتُعاد بالمعرّف نفسه
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException
                                       || ex.GetType().Name.Contains("BrokenCircuit", StringComparison.Ordinal)
                                       || ex.GetType().Name.Contains("Timeout", StringComparison.Ordinal))
#pragma warning restore CA1031
        {
            batch.MarkFailedAttempt($"تعذر الوصول إلى ERP: {ex.Message}", now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>المهمة الليلية: أمس لكل شركة، ثم كل دفعة معلّقة بسبب انقطاع سابق.</summary>
    public async Task RunNightlyAsync(CancellationToken cancellationToken)
    {
        var yesterday = Yesterday(time);
        foreach (var company in await organization.GetCompanyIdsAsync(cancellationToken))
        {
            await ExportDayAsync(company, yesterday, "المصدّر الليلي", cancellationToken);
        }

        var pending = await db.Batches.Where(b => b.Status == ExportStatus.Pending && b.BusinessDate < yesterday).ToListAsync(cancellationToken);
        foreach (var batch in pending)
        {
            await SendAsync(batch, cancellationToken);
        }
    }

    private static ExportResult Result(ErpExportBatch b, bool alreadyPosted) =>
        new(b.Id, b.BusinessDate, b.BranchCode, b.Status.ToString(), b.Lines, b.ErpReference, b.Error, alreadyPosted);
}

// ---------- الشاشة ----------

public sealed record BatchView(
    Guid Id, DateOnly BusinessDate, string BranchCode, string Status, int Lines, int Invoices, int Receipts, int Returns, decimal InvoicesTotal,
    decimal ReceiptsTotal, decimal ReturnsTotal, string? ErpReference, string? Error, int Attempts, DateTime CreatedAtUtc, DateTime? LastAttemptAtUtc,
    DateTime? PostedAtUtc, string RequestedByName, string? AcknowledgedBy);

public sealed record ErpBoard(bool Reachable, string? ReachError, DateOnly LastClosedDay, IReadOnlyList<DateOnly> MissingDays, IReadOnlyList<BatchView> Batches);

public sealed record GetErpBoardQuery : IQuery<ErpBoard>;

internal sealed class GetErpBoardHandler(IIntegrationDbContext db, IErpConnector erp, ISalesDirectory sales, ICurrentUser user, TimeProvider time)
    : IQueryHandler<GetErpBoardQuery, ErpBoard>
{
    public async Task<Result<ErpBoard>> Handle(GetErpBoardQuery query, CancellationToken cancellationToken)
    {
        var company = user.Scope.CompanyId ?? Guid.Empty;
        var batches = await db.Batches.AsNoTracking().Where(b => b.CompanyId == company).OrderByDescending(b => b.BusinessDate).Take(60).ToListAsync(cancellationToken);

        // فحص اتصال خفيف: طلب أرصدة مستودع وهمي
        string? error = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(2));
            await erp.GetStockBalancesAsync("PING", cts.Token);
        }
#pragma warning disable CA1031 // نعرض حالة الاتصال فقط
        catch (Exception ex)
#pragma warning restore CA1031
        {
            error = ex is OperationCanceledException && !cancellationToken.IsCancellationRequested
                ? "لم يستجب ERP خلال ثانيتين"
                : $"تعذر الاتصال بـ ERP: {ex.GetBaseException().Message}";
        }

        // أيام آخر أسبوعين المنقضية التي فيها مستندات ولم تُرحَّل دفعتها بعد (أيام العطل بلا مستندات لا تُعد ناقصة)
        var yesterday = ErpExporter.Yesterday(time);
        var posted = batches.Where(b => b.Status == ExportStatus.Posted).Select(b => b.BusinessDate).ToHashSet();
        var withDocuments = await sales.GetDocumentDaysAsync(company, yesterday.AddDays(-13), yesterday, cancellationToken);
        var missing = withDocuments.Where(d => !posted.Contains(d)).ToList();

        return new ErpBoard(error is null, error, yesterday, missing, batches.Select(b => new BatchView(
            b.Id, b.BusinessDate, b.BranchCode, b.Status.ToString(), b.Lines, b.Invoices, b.Receipts, b.Returns, b.InvoicesTotal, b.ReceiptsTotal, b.ReturnsTotal,
            b.ErpReference, b.Error, b.Attempts, b.CreatedAtUtc, b.LastAttemptAtUtc, b.PostedAtUtc, b.RequestedByName, b.AcknowledgedBy)).ToList());
    }
}

public sealed record ExportDayCommand(DateOnly Date) : ICommand<IReadOnlyList<ExportResult>>;

internal sealed class ExportDayHandler(ErpExporter exporter, ICurrentUser user, TimeProvider time) : ICommandHandler<ExportDayCommand, IReadOnlyList<ExportResult>>
{
    public async Task<Result<IReadOnlyList<ExportResult>>> Handle(ExportDayCommand command, CancellationToken cancellationToken)
    {
        if (command.Date > ErpExporter.Yesterday(time))
        {
            return IntegrationErrors.DayNotClosed;
        }

        var results = await exporter.ExportDayAsync(user.Scope.CompanyId ?? Guid.Empty, command.Date, user.FullName ?? user.UserName ?? "مسؤول التكامل", cancellationToken);
        return Result.Success(results);
    }
}

public sealed record ResendBatchCommand(Guid Id) : ICommand<ExportResult>;

internal sealed class ResendBatchHandler(IIntegrationDbContext db, ErpExporter exporter, ICurrentUser user) : ICommandHandler<ResendBatchCommand, ExportResult>
{
    public async Task<Result<ExportResult>> Handle(ResendBatchCommand command, CancellationToken cancellationToken)
    {
        var batch = await db.Batches.FirstOrDefaultAsync(b => b.Id == command.Id && b.CompanyId == user.Scope.CompanyId, cancellationToken);
        if (batch is null)
        {
            return IntegrationErrors.BatchNotFound;
        }

        if (batch.Status != ExportStatus.Posted)
        {
            await exporter.SendAsync(batch, cancellationToken);
        }

        return new ExportResult(batch.Id, batch.BusinessDate, batch.BranchCode, batch.Status.ToString(), batch.Lines, batch.ErpReference, batch.Error, false);
    }
}
