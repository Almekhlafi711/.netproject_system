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
