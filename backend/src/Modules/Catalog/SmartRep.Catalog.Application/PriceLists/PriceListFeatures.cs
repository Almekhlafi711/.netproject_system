using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Application.Products;
using SmartRep.Catalog.Domain;
using SmartRep.Catalog.Domain.PriceLists;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Catalog.Application.PriceLists;

// قوائم الأسعار (FR-04): لكل قائمة سعر وحد أدنى لكل صنف (BR-05)، وفترة سريان،
// وقائمة افتراضية واحدة. يمكن إنشاء قائمة جديدة نسخاً من أخرى مع رفع أو خفض بنسبة.

public sealed record PriceListResponse(
    Guid Id, string Code, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo,
    bool IsDefault, bool IsActive, bool IsCurrent, int LinesCount, decimal? AverageMargin);

public sealed record PriceListLineResponse(
    Guid ProductId, string ProductCode, string ProductName, string Category, string Unit,
    decimal StandardCost, decimal Price, decimal MinPrice, decimal? MarginPercent, bool BelowCost);

public sealed record PriceListDetailResponse(PriceListResponse Header, IReadOnlyList<PriceListLineResponse> Lines);

internal static class Today
{
    public static DateOnly Of(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}

// ---------------------------------------------------------------------------

public sealed record GetPriceListsQuery : IQuery<IReadOnlyList<PriceListResponse>>;

internal sealed class GetPriceListsHandler(ICatalogDbContext db, TimeProvider time) : IQueryHandler<GetPriceListsQuery, IReadOnlyList<PriceListResponse>>
{
    public async Task<Result<IReadOnlyList<PriceListResponse>>> Handle(GetPriceListsQuery query, CancellationToken cancellationToken)
    {
        var lists = await db.PriceLists.AsNoTracking().OrderByDescending(l => l.IsDefault).ThenBy(l => l.Code).ToListAsync(cancellationToken);
        var lines = await (from l in db.PriceListLines.AsNoTracking()
                           join p in db.Products.AsNoTracking() on l.ProductId equals p.Id
                           select new { l.PriceListId, l.Price, p.StandardCost })
            .ToListAsync(cancellationToken);
        var today = Today.Of(time);

        return lists.Select(list =>
        {
            var own = lines.Where(l => l.PriceListId == list.Id).ToList();
            var margins = own.Select(l => Margin.Of(l.Price, l.StandardCost)!.Value).ToList();
            return new PriceListResponse(
                list.Id, list.Code, list.Name, list.Currency, list.ValidFrom, list.ValidTo, list.IsDefault, list.IsActive,
                list.IsValidOn(today), own.Count, margins.Count > 0 ? Math.Round(margins.Average(), 1) : null);
        }).ToList();
    }
}

public sealed record GetPriceListQuery(Guid Id) : IQuery<PriceListDetailResponse>;

internal sealed class GetPriceListHandler(ICatalogDbContext db, TimeProvider time) : IQueryHandler<GetPriceListQuery, PriceListDetailResponse>
{
    public async Task<Result<PriceListDetailResponse>> Handle(GetPriceListQuery query, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.AsNoTracking().FirstOrDefaultAsync(l => l.Id == query.Id, cancellationToken);
        if (list is null)
        {
            return CatalogErrors.PriceListNotFound;
        }

        var lines = await (from l in db.PriceListLines.AsNoTracking()
                           join p in db.Products.AsNoTracking() on l.ProductId equals p.Id
                           where l.PriceListId == list.Id
                           orderby p.Category, p.Name
                           select new { l.ProductId, p.Code, p.Name, p.Category, p.Unit, p.StandardCost, l.Price, l.MinPrice })
            .ToListAsync(cancellationToken);

        var items = lines.Select(l => new PriceListLineResponse(
            l.ProductId, l.Code, l.Name, l.Category, l.Unit, l.StandardCost, l.Price, l.MinPrice,
            Margin.Of(l.Price, l.StandardCost), l.MinPrice < l.StandardCost)).ToList();

        var margins = items.Where(i => i.MarginPercent.HasValue).Select(i => i.MarginPercent!.Value).ToList();
        var header = new PriceListResponse(
            list.Id, list.Code, list.Name, list.Currency, list.ValidFrom, list.ValidTo, list.IsDefault, list.IsActive,
            list.IsValidOn(Today.Of(time)), items.Count, margins.Count > 0 ? Math.Round(margins.Average(), 1) : null);

        return new PriceListDetailResponse(header, items);
    }
}

// ---------------------------------------------------------------------------

// CopyFromId: نسخ أسعار قائمة موجودة إلى الجديدة.
// AdjustPercent: نسبة تعديل الأسعار المنسوخة (5 = رفع 5%، و-3 = خفض 3%).
public sealed record CreatePriceListCommand(
    string Code, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo,
    Guid? CopyFromId, decimal AdjustPercent) : ICommand<Guid>;

internal sealed class CreatePriceListValidator : AbstractValidator<CreatePriceListCommand>
{
    public CreatePriceListValidator()
    {
        RuleFor(c => c.Code).NotEmpty().WithMessage("رمز القائمة مطلوب.").MaximumLength(20)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز القائمة يقبل الحروف اللاتينية والأرقام والشرطة فقط.");
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم القائمة مطلوب.").MaximumLength(120);
        RuleFor(c => c.Currency).NotEmpty().Length(3).WithMessage("رمز العملة من 3 أحرف (مثل YER).");
        RuleFor(c => c.AdjustPercent).InclusiveBetween(-50, 100).WithMessage("نسبة التعديل بين -50% و100%.");
    }
}

internal sealed class CreatePriceListHandler(ICatalogDbContext db, ICurrentUser currentUser) : ICommandHandler<CreatePriceListCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePriceListCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return CatalogErrors.NoCompany;
        }

        var code = command.Code.Trim().ToUpperInvariant();
        if (await db.PriceLists.IgnoreQueryFilters([QueryFilters.SoftDelete]).AnyAsync(l => l.Code == code, cancellationToken))
        {
            return CatalogErrors.DuplicateCode(code);
        }

        var created = PriceList.Create(companyId, code, command.Name, command.Currency, command.ValidFrom, command.ValidTo);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var list = created.Value;
        if (command.CopyFromId is { } sourceId)
        {
            // الأسطر بلا عمود شركة؛ نتحقق من القائمة المصدر عبر جدول القوائم المُرشَّح بالشركة
            if (!await db.PriceLists.AnyAsync(l => l.Id == sourceId, cancellationToken))
            {
                return CatalogErrors.PriceListNotFound;
            }

            var source = await db.PriceListLines.AsNoTracking().Where(l => l.PriceListId == sourceId).ToListAsync(cancellationToken);
            var factor = 1 + (command.AdjustPercent / 100m);
            var copied = list.SetPrices(source
                .Select(l => new PriceInput(l.ProductId, Math.Round(l.Price * factor, 2), Math.Round(l.MinPrice * factor, 2)))
                .ToList());
            if (copied.IsFailure)
            {
                return copied.Error;
            }
        }

        // أول قائمة في الشركة تصبح الافتراضية تلقائياً
        if (!await db.PriceLists.AnyAsync(cancellationToken))
        {
            list.SetDefault(true);
        }

        db.PriceLists.Add(list);
        await db.SaveChangesAsync(cancellationToken);
        return list.Id;
    }
}

public sealed record UpdatePriceListCommand(Guid Id, string Name, string Currency, DateOnly ValidFrom, DateOnly? ValidTo) : ICommand;

internal sealed class UpdatePriceListValidator : AbstractValidator<UpdatePriceListCommand>
{
    public UpdatePriceListValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم القائمة مطلوب.").MaximumLength(120);
        RuleFor(c => c.Currency).NotEmpty().Length(3).WithMessage("رمز العملة من 3 أحرف (مثل YER).");
    }
}

internal sealed class UpdatePriceListHandler(ICatalogDbContext db) : ICommandHandler<UpdatePriceListCommand>
{
    public async Task<Result> Handle(UpdatePriceListCommand command, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        if (list is null)
        {
            return Result.Failure(CatalogErrors.PriceListNotFound);
        }

        var result = list.Update(command.Name, command.Currency, command.ValidFrom, command.ValidTo);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SetPriceListPricesCommand(Guid Id, IReadOnlyList<PriceInput> Prices) : ICommand;

internal sealed class SetPriceListPricesValidator : AbstractValidator<SetPriceListPricesCommand>
{
    public SetPriceListPricesValidator() =>
        RuleFor(c => c.Prices).NotNull().Must(p => p.Count <= 5000).WithMessage("عدد الأسطر كبير جداً.");
}

internal sealed class SetPriceListPricesHandler(ICatalogDbContext db) : ICommandHandler<SetPriceListPricesCommand>
{
    public async Task<Result> Handle(SetPriceListPricesCommand command, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.Include(l => l.Lines).FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        if (list is null)
        {
            return Result.Failure(CatalogErrors.PriceListNotFound);
        }

        // كل الأصناف يجب أن تكون من أصناف الشركة (المرشح يضمن الشركة)
        var ids = command.Prices.Select(p => p.ProductId).Distinct().ToList();
        var known = await db.Products.CountAsync(p => ids.Contains(p.Id), cancellationToken);
        if (known != ids.Count)
        {
            return Result.Failure(CatalogErrors.UnknownProducts);
        }

        var result = list.SetPrices(command.Prices);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SetDefaultPriceListCommand(Guid Id) : ICommand;

internal sealed class SetDefaultPriceListHandler(ICatalogDbContext db) : ICommandHandler<SetDefaultPriceListCommand>
{
    public async Task<Result> Handle(SetDefaultPriceListCommand command, CancellationToken cancellationToken)
    {
        var lists = await db.PriceLists.ToListAsync(cancellationToken);
        var target = lists.Find(l => l.Id == command.Id);
        if (target is null)
        {
            return Result.Failure(CatalogErrors.PriceListNotFound);
        }

        // واحدة فقط افتراضية: نزيل العلامة عن البقية في نفس المعاملة
        foreach (var list in lists)
        {
            list.SetDefault(list.Id == command.Id);
        }

        target.SetActive(true);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetPriceListActiveCommand(Guid Id, bool Active) : ICommand;

internal sealed class SetPriceListActiveHandler(ICatalogDbContext db) : ICommandHandler<SetPriceListActiveCommand>
{
    public async Task<Result> Handle(SetPriceListActiveCommand command, CancellationToken cancellationToken)
    {
        var list = await db.PriceLists.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        if (list is null)
        {
            return Result.Failure(CatalogErrors.PriceListNotFound);
        }

        var result = list.SetActive(command.Active);
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
