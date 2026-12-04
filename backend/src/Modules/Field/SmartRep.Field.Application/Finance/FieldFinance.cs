using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Files;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Domain;
using SmartRep.Field.Domain.Finance;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Field.Application.Finance;

// ============================================================================
// مالية الميدان: المصروفات (UC-20)، الإغلاق اليومي والمطابقة (UC-19)، العهد والأصول (UC-22).
// كل ما يتجاوز صلاحية منفذه يدخل محرك الاعتماد الموحد، وأثر قراره في ملف لكل نوع (ExpenseApprovalEffect وأخواته).
// ============================================================================

/// <summary>ملف مرفوع من الواجهة (صورة إيصال، محضر تسليم).</summary>
public sealed record UploadedFieldFile(string FileName, Stream Content);

/// <summary>ملف للتنزيل.</summary>
public sealed record FieldDownload(Stream Content, string FileName, string ContentType);

/// <summary>فحص المرفق من محتواه الفعلي ثم حفظه (نفس سياسة الأرشيف: لا يُقبل ملف تنفيذي أُعيدت تسميته).</summary>
public sealed class FieldFiles(IFileStorage storage)
{
    public async Task<Result<Attachment?>> SaveAsync(UploadedFieldFile? file, string category, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return Result.Success<Attachment?>(null);
        }

        var check = await storage.InspectAsync(file.Content, file.FileName, cancellationToken);
        if (!check.IsValid)
        {
            return FieldErrors.InvalidFile(file.FileName, check.Reason ?? "نوع غير مسموح");
        }

        if (file.Content.CanSeek)
        {
            file.Content.Position = 0;
        }

        var stored = await storage.SaveAsync(file.Content, check.ContentType!, category, cancellationToken);
        return new Attachment(stored.StorageKey, Path.GetFileName(file.FileName), stored.ContentType);
    }
}

public static class FieldFinanceText
{
    public static string Category(ExpenseCategory c) => c switch
    {
        ExpenseCategory.Fuel => "وقود",
        ExpenseCategory.Meals => "وجبات",
        ExpenseCategory.Maintenance => "صيانة",
        ExpenseCategory.Parking => "مواقف ورسوم",
        ExpenseCategory.Loading => "تحميل وتنزيل",
        ExpenseCategory.Communication => "اتصالات",
        _ => "أخرى",
    };
}

// ---------------------------------------------------------------------------
// العهد: التسليم والتسوية
// ---------------------------------------------------------------------------

public sealed record DeliverCustodyCommand(Guid Id, UploadedFieldFile? File) : ICommand;

internal sealed class DeliverCustodyHandler(IFieldDbContext db, FieldAccess access, FieldFiles files, TimeProvider time) : ICommandHandler<DeliverCustodyCommand>
{
    public async Task<Result> Handle(DeliverCustodyCommand command, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        var attachment = await files.SaveAsync(command.File, "custody", cancellationToken);
        if (attachment.IsFailure)
        {
            return Result.Failure(attachment.Error);
        }

        var result = custody.Deliver(access.Viewer.Name, attachment.Value, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SettleCustodyCommand(Guid Id, decimal SettledAmount, string? Note, UploadedFieldFile? File) : ICommand;

internal sealed class SettleCustodyHandler(IFieldDbContext db, FieldAccess access, FieldFiles files, TimeProvider time) : ICommandHandler<SettleCustodyCommand>
{
    public async Task<Result> Handle(SettleCustodyCommand command, CancellationToken cancellationToken)
    {
        var custody = await db.Custodies.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (custody is null)
        {
            return Result.Failure(FieldErrors.CustodyNotFound);
        }

        var attachment = await files.SaveAsync(command.File, "custody", cancellationToken);
        if (attachment.IsFailure)
        {
            return Result.Failure(attachment.Error);
        }

        var result = custody.Settle(access.Viewer.Name, command.SettledAmount, command.Note, attachment.Value, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

