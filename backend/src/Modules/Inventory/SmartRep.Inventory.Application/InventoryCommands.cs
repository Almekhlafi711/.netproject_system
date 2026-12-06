using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Domain;
using SmartRep.Inventory.Domain.Documents;
using SmartRep.Inventory.Domain.Stock;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Inventory.Application;

// ============================================================================
// أوامر المخزون المتحرك (FR-13): الطلب ← التحميل ← الاستلام، التحويل والإرجاع، الجرد والتسوية.
// كل تغيير في رصيد يمر عبر حركة مستقلة مرتبطة بمستندها (BR-09). لا تعديل مباشر لأي رصيد.
// ============================================================================

internal sealed class LinesValidator : AbstractValidator<IReadOnlyList<QtyLine>>
{
    public LinesValidator()
    {
        RuleFor(l => l).NotEmpty().WithMessage("أضف صنفاً واحداً على الأقل.").Must(l => l.Count <= 300);
        RuleForEach(l => l).ChildRules(line => line.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).LessThanOrEqualTo(1_000_000));
    }
}

// ---------------------------------------------------------------------------

public sealed record CreateLocationCommand(LocationKind Kind, string Code, string Name, Guid? RepId, string? PlateNumber) : ICommand<Guid>;

internal sealed class CreateLocationValidator : AbstractValidator<CreateLocationCommand>
{
    public CreateLocationValidator()
    {
        RuleFor(c => c.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9-]+$").WithMessage("الرمز يقبل الحروف اللاتينية والأرقام والشرطة.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("الاسم مطلوب.").MaximumLength(120);
        RuleFor(c => c.RepId).NotEmpty().When(c => c.Kind == LocationKind.Van).WithMessage("حدد مندوب السيارة.");
        RuleFor(c => c.PlateNumber).MaximumLength(20);
    }
}

internal sealed class CreateLocationHandler(IInventoryDbContext db, ICurrentUser user, IUserDirectory users) : ICommandHandler<CreateLocationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateLocationCommand command, CancellationToken cancellationToken)
    {
        if (user.Scope.CompanyId is not { } companyId || user.Scope.BranchId is not { } branchId)
        {
            return InventoryErrors.NoCompany;
        }

        var code = command.Code.Trim().ToUpperInvariant();
        if (await db.Locations.IgnoreQueryFilters().AnyAsync(l => l.CompanyId == companyId && l.Code == code, cancellationToken))
        {
            return InventoryErrors.DuplicateCode;
        }

        StockLocation location;
        if (command.Kind == LocationKind.Van)
        {
            var found = await users.GetUsersAsync([command.RepId!.Value], cancellationToken);
            var rep = found.Count > 0 ? found[0] : null;
            if (rep is null || !rep.Roles.Contains(Roles.SalesRep) || rep.BranchId != branchId)
            {
                return InventoryErrors.NotYourVan;
            }

            location = StockLocation.Van(companyId, branchId, code, command.Name, rep.Id, rep.FullName, rep.TeamId, command.PlateNumber);
        }
        else
        {
            location = StockLocation.Warehouse(companyId, branchId, code, command.Name);
        }

        db.Locations.Add(location);
        await db.SaveChangesAsync(cancellationToken);
        return location.Id;
    }
}

// ---------------------------------------------------------------------------

public sealed record SubmitRequestCommand(IReadOnlyList<QtyLine> Lines, DateOnly? NeededFor, Guid? WarehouseId, string? Notes) : ICommand<Guid>;

internal sealed class SubmitRequestValidator : AbstractValidator<SubmitRequestCommand>
{
    public SubmitRequestValidator()
    {
        RuleFor(c => c.Lines).SetValidator(new LinesValidator());
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class SubmitRequestHandler(
    IInventoryDbContext db, InventoryAccess access, ProductResolver products, IDocumentNumbers numbers, TimeProvider time)
    : ICommandHandler<SubmitRequestCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SubmitRequestCommand command, CancellationToken cancellationToken)
    {
        var van = await access.MyVanAsync(cancellationToken);
        if (van is null)
        {
            return InventoryErrors.NoVan;
        }

        var warehouse = await db.Locations.IgnoreQueryFilters()
            .Where(l => l.BranchId == van.BranchId && l.Kind == LocationKind.Warehouse && l.IsActive && (command.WarehouseId == null || l.Id == command.WarehouseId))
            .FirstOrDefaultAsync(cancellationToken);
        if (warehouse is null)
        {
            return InventoryErrors.LocationNotFound;
        }

        var lines = await products.ResolveAsync(command.Lines, cancellationToken);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddHours(3));
        var number = await numbers.NextAsync("REQ", van.BranchId, cancellationToken);
        var request = StockRequest.Submit(number, van, warehouse, lines.Value, command.NeededFor ?? today.AddDays(1), command.Notes);
        db.Requests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        return request.Id;
    }
}

public sealed record CancelRequestCommand(Guid Id) : ICommand;

internal sealed class CancelRequestHandler(IInventoryDbContext db, ICurrentUser user) : ICommandHandler<CancelRequestCommand>
{
    public async Task<Result> Handle(CancelRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null)
        {
            return Result.Failure(InventoryErrors.RequestNotFound);
        }

        var result = request.Cancel(user.UserId);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

/// <summary>
/// تحميل طلب المندوب: أمين المستودع يحدد الكميات المحمّلة فعلاً (حتى المطلوبة ومتاح المستودع)،
/// فتخرج من المستودع وتصبح «في الطريق» حتى يؤكد المندوب استلامها في سيارته.
/// </summary>
public sealed record LoadRequestCommand(Guid RequestId, IReadOnlyList<QtyLine>? Lines, string? Notes) : ICommand<Guid>;

internal sealed class LoadRequestHandler(
    IInventoryDbContext db, InventoryAccess access, StockPoster poster, IDocumentNumbers numbers, TimeProvider time)
    : ICommandHandler<LoadRequestCommand, Guid>
{
    public async Task<Result<Guid>> Handle(LoadRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.Requests.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == command.RequestId, cancellationToken);
        if (request is null)
        {
            return InventoryErrors.RequestNotFound;
        }

        var warehouse = await db.Locations.FirstOrDefaultAsync(l => l.Id == request.WarehouseId, cancellationToken);
        var van = await db.Locations.FirstOrDefaultAsync(l => l.Id == request.VanId, cancellationToken);
        if (warehouse is null || van is null)
        {
            return InventoryErrors.LocationNotFound;
        }

        // الكمية المحمّلة: ما حدده أمين المستودع، أو المطلوب كاملاً، ولا تتجاوز المطلوب
        var overrides = command.Lines?.ToDictionary(l => l.ProductId, l => l.Quantity) ?? [];
        var lines = request.Lines
            .Select(l => (Product: new ProductRef(l.ProductId, l.ProductCode, l.ProductName, l.UnitCost), Quantity: Math.Min(l.Quantity, overrides.GetValueOrDefault(l.ProductId, l.Quantity))))
            .Where(l => l.Quantity > 0)
            .ToList();
        if (lines.Count == 0)
        {
            return InventoryErrors.EmptyLines;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var number = await numbers.NextAsync("LOD", request.BranchId, cancellationToken);
        var transfer = StockTransfer.Dispatch(number, TransferKind.Loading, warehouse, van, lines, access.Me, now, command.Notes, request.Id);
        var doc = new DocumentRef("Loading", transfer.Id, number);
        foreach (var (product, qty) in lines)
        {
            var posted = await poster.PostAsync(warehouse, product, -qty, MovementType.TransferOut, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        var marked = request.MarkLoaded(transfer.Id, access.Me, now);
        if (marked.IsFailure)
        {
            return marked.Error;
        }

        db.Transfers.Add(transfer);
        await db.SaveChangesAsync(cancellationToken);
        return transfer.Id;
    }
}

public sealed record RejectRequestCommand(Guid Id, string Reason) : ICommand;

internal sealed class RejectRequestHandler(IInventoryDbContext db, InventoryAccess access, TimeProvider time) : ICommandHandler<RejectRequestCommand>
{
    public async Task<Result> Handle(RejectRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null)
        {
            return Result.Failure(InventoryErrors.RequestNotFound);
        }

        var result = request.Reject(command.Reason, access.Me, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

// ---------------------------------------------------------------------------

public sealed record CreateTransferCommand(Guid FromLocationId, Guid ToLocationId, IReadOnlyList<QtyLine> Lines, string? Notes) : ICommand<Guid>;

internal sealed class CreateTransferValidator : AbstractValidator<CreateTransferCommand>
{
    public CreateTransferValidator()
    {
        RuleFor(c => c.Lines).SetValidator(new LinesValidator());
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

/// <summary>تحويل يدوي بين موقعين (أو إرجاع من سيارة للمستودع): يخرج من المصدر فوراً ويبقى «في الطريق».</summary>
internal sealed class CreateTransferHandler(
    IInventoryDbContext db, InventoryAccess access, ProductResolver products, StockPoster poster, IDocumentNumbers numbers, TimeProvider time)
    : ICommandHandler<CreateTransferCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTransferCommand command, CancellationToken cancellationToken)
    {
        if (command.FromLocationId == command.ToLocationId)
        {
            return InventoryErrors.SameLocation;
        }

        var from = await db.Locations.FirstOrDefaultAsync(l => l.Id == command.FromLocationId && l.IsActive, cancellationToken);
        // الوجهة قد تكون خارج نطاق المرسل (سيارة فريق آخر)، لكنها يجب أن تكون في نفس الشركة والفرع
        var to = await db.Locations.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == command.ToLocationId && l.IsActive, cancellationToken);
        if (from is null || to is null || to.CompanyId != from.CompanyId || to.BranchId != from.BranchId)
        {
            return InventoryErrors.LocationNotFound;
        }

        var lines = await products.ResolveAsync(command.Lines, cancellationToken);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var kind = from.Kind == LocationKind.Van && to.Kind == LocationKind.Warehouse ? TransferKind.Return : TransferKind.Transfer;
        var now = time.GetUtcNow().UtcDateTime;
        var number = await numbers.NextAsync(kind == TransferKind.Return ? "RET" : "TRF", from.BranchId, cancellationToken);
        var transfer = StockTransfer.Dispatch(number, kind, from, to, lines.Value, access.Me, now, command.Notes, null);
        var doc = new DocumentRef(kind.ToString(), transfer.Id, number);
        foreach (var (product, qty) in lines.Value)
        {
            var posted = await poster.PostAsync(from, product, -qty, MovementType.TransferOut, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        db.Transfers.Add(transfer);
        await db.SaveChangesAsync(cancellationToken);
        return transfer.Id;
    }
}

public sealed record ReceiveTransferCommand(Guid Id, IReadOnlyList<QtyLine>? Lines, string? Note) : ICommand<TransferStatus>;

internal sealed class ReceiveTransferValidator : AbstractValidator<ReceiveTransferCommand>
{
    public ReceiveTransferValidator() => RuleFor(c => c.Note).MaximumLength(500);
}

/// <summary>تأكيد الاستلام في الوجهة: يُدخل المستلم فعلاً، والنقص يبقى فرقاً بانتظار اعتماد شخص آخر.</summary>
internal sealed class ReceiveTransferHandler(IInventoryDbContext db, InventoryAccess access, StockPoster poster, TimeProvider time)
    : ICommandHandler<ReceiveTransferCommand, TransferStatus>
{
    public async Task<Result<TransferStatus>> Handle(ReceiveTransferCommand command, CancellationToken cancellationToken)
    {
        var transfer = await db.Transfers.Include(t => t.Lines).FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (transfer is null)
        {
            return InventoryErrors.TransferNotFound;
        }

        var to = await db.Locations.IgnoreQueryFilters().FirstAsync(l => l.Id == transfer.ToLocationId, cancellationToken);
        if (!access.CanReceiveInto(to))
        {
            return InventoryErrors.NotReceiver;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var received = command.Lines?.ToDictionary(l => l.ProductId, l => l.Quantity) ?? [];
        var result = transfer.Receive(received, access.Me, now, command.Note);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var doc = new DocumentRef(transfer.Kind.ToString(), transfer.Id, transfer.Number);
        foreach (var line in transfer.Lines.Where(l => l.Received > 0))
        {
            var posted = await poster.PostAsync(to, line.Product, line.Received!.Value, MovementType.TransferIn, doc, access.Me, now, cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return transfer.Status;
    }
}

public sealed record SettleVarianceCommand(Guid Id) : ICommand;

internal sealed class SettleVarianceHandler(IInventoryDbContext db, InventoryAccess access, TimeProvider time) : ICommandHandler<SettleVarianceCommand>
{
    public async Task<Result> Handle(SettleVarianceCommand command, CancellationToken cancellationToken)
    {
        var transfer = await db.Transfers.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (transfer is null)
        {
            return Result.Failure(InventoryErrors.TransferNotFound);
        }

        var result = transfer.SettleVariance(access.Me, time.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

// ---------------------------------------------------------------------------

/// <summary>جرد أعمى: المندوب يرسل ما عدّه فقط، والخادم يلتقط رصيد النظام لحظة التسليم.</summary>
public sealed record SubmitCountCommand(Guid? LocationId, IReadOnlyList<QtyLine> Lines, string? Notes) : ICommand<Guid>;

internal sealed class SubmitCountHandler(
    IInventoryDbContext db, InventoryAccess access, ICatalogDirectory catalog, IDocumentNumbers numbers, TimeProvider time)
    : ICommandHandler<SubmitCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SubmitCountCommand command, CancellationToken cancellationToken)
    {
        var location = access.IsRep
            ? await access.MyVanAsync(cancellationToken)
            : await db.Locations.FirstOrDefaultAsync(l => l.Id == command.LocationId, cancellationToken);
        if (location is null)
        {
            return access.IsRep ? InventoryErrors.NoVan : InventoryErrors.LocationNotFound;
        }

        if (await db.Counts.AnyAsync(c => c.LocationId == location.Id && c.Status == CountStatus.Submitted, cancellationToken))
        {
            return InventoryErrors.PendingCountExists;
        }

        // كل صنف له رصيد في الموقع يدخل الجرد (غير المعدود = صفر)، مع ما عُدّ من أصناف أخرى
        var balances = await db.Balances.AsNoTracking().Where(b => b.LocationId == location.Id && b.Quantity != 0)
            .ToDictionaryAsync(b => b.ProductId, b => b.Quantity, cancellationToken);
        var counted = command.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var ids = balances.Keys.Union(counted.Keys).ToList();
        var products = (await catalog.GetProductsAsync(ids, cancellationToken)).ToDictionary(p => p.Id);
        if (ids.Any(id => !products.ContainsKey(id)))
        {
            return InventoryErrors.UnknownProducts;
        }

        var lines = ids.Select(id =>
        {
            var p = products[id];
            return (new ProductRef(p.Id, p.Code, p.Name, p.StandardCost), balances.GetValueOrDefault(id), counted.GetValueOrDefault(id));
        }).ToList();

        var number = await numbers.NextAsync("CNT", location.BranchId, cancellationToken);
        var count = StockCount.Submit(number, location, lines, access.Me, time.GetUtcNow().UtcDateTime, command.Notes);
        db.Counts.Add(count);
        await db.SaveChangesAsync(cancellationToken);
        return count.Id;
    }
}

public sealed record ReviewCountCommand(Guid Id, bool Approve, string? Note) : ICommand;

/// <summary>اعتماد الجرد: كل فرق يصبح حركة تسوية مستقلة مرتبطة بمستند الجرد (BR-09).</summary>
internal sealed class ReviewCountHandler(IInventoryDbContext db, InventoryAccess access, StockPoster poster, TimeProvider time) : ICommandHandler<ReviewCountCommand>
{
    public async Task<Result> Handle(ReviewCountCommand command, CancellationToken cancellationToken)
    {
        var count = await db.Counts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (count is null)
        {
            return Result.Failure(InventoryErrors.CountNotFound);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var result = count.Review(command.Approve, access.Me, command.Note, now);
        if (result.IsFailure)
        {
            return result;
        }

        if (command.Approve)
        {
            var location = await db.Locations.IgnoreQueryFilters().FirstAsync(l => l.Id == count.LocationId, cancellationToken);
            var doc = new DocumentRef("Count", count.Id, count.Number);
            foreach (var line in count.Lines.Where(l => l.Difference != 0))
            {
                // التسوية ترحّل الفرق المعتمد. وإن نقص الرصيد بعد الجرد حتى صار الفرق يجعله سالباً، تُرفض برصيد غير كافٍ
                // (F5.3: لا رصيد سالب أبداً)، فيُعاد الجرد على الرصيد الحالي
                var posted = await poster.PostAsync(location, line.Product, line.Difference, MovementType.Adjustment, doc, access.Me, now, cancellationToken);
                if (posted.IsFailure)
                {
                    return posted;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
