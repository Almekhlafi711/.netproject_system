using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Companies;

// بيانات الشركة: تُنشأ مرة واحدة عند التنصيب (عبر الزرع الأولي)، ويُعدَّل اسمها ورقمها الضريبي فقط.

public sealed record CompanyResponse(Guid Id, string Code, string Name, string? TaxNumber, bool IsActive);

/// <summary>الشركة الحالية للمستخدم (من نطاقه).</summary>
public sealed record GetMyCompanyQuery : IQuery<CompanyResponse>;

internal sealed class GetMyCompanyHandler(IOrganizationDbContext db) : IQueryHandler<GetMyCompanyQuery, CompanyResponse>
{
    public async Task<Result<CompanyResponse>> Handle(GetMyCompanyQuery query, CancellationToken cancellationToken)
    {
        // مرشح النطاق على جدول الشركات يعيد شركة المستخدم فقط
        var company = await db.Companies.AsNoTracking()
            .Select(c => new CompanyResponse(c.Id, c.Code, c.Name, c.TaxNumber, c.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

        return company is null ? OrganizationErrors.CompanyNotFound : company;
    }
}

public sealed record UpdateCompanyCommand(Guid Id, string Name, string? TaxNumber) : ICommand;

internal sealed class UpdateCompanyValidator : AbstractValidator<UpdateCompanyCommand>
{
    public UpdateCompanyValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم الشركة مطلوب.").MaximumLength(200);
        RuleFor(c => c.TaxNumber).MaximumLength(50);
    }
}

internal sealed class UpdateCompanyHandler(IOrganizationDbContext db) : ICommandHandler<UpdateCompanyCommand>
{
    public async Task<Result> Handle(UpdateCompanyCommand command, CancellationToken cancellationToken)
    {
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (company is null)
        {
            return Result.Failure(OrganizationErrors.CompanyNotFound);
        }

        company.Update(command.Name, command.TaxNumber);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
