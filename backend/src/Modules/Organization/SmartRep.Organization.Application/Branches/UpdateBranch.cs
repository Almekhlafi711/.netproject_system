using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Branches;

// حالة الاستخدام: تعديل بيانات فرع. الرمز لا يُعدَّل لأنه جزء من أرقام مستندات صدرت سابقاً.

public sealed record UpdateBranchCommand(Guid Id, string Name, string? City, string? Address, string? Phone) : ICommand;

internal sealed class UpdateBranchValidator : AbstractValidator<UpdateBranchCommand>
{
    public UpdateBranchValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Name)
            .NotEmpty().WithMessage("اسم الفرع مطلوب.")
            .MaximumLength(150).WithMessage("اسم الفرع لا يتجاوز 150 حرفاً.");
        RuleFor(c => c.City).MaximumLength(100);
        RuleFor(c => c.Address).MaximumLength(300);
        RuleFor(c => c.Phone).MaximumLength(30);
    }
}

internal sealed class UpdateBranchHandler(IOrganizationDbContext db) : ICommandHandler<UpdateBranchCommand>
{
    public async Task<Result> Handle(UpdateBranchCommand command, CancellationToken cancellationToken)
    {
        // مرشح النطاق مفعّل: الفرع خارج نطاق المستخدم يظهر له «غير موجود»
        // (لا نقول «ممنوع» حتى لا نكشف وجود سجلات لا يحق له معرفتها)
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (branch is null)
        {
            return Result.Failure(OrganizationErrors.BranchNotFound);
        }

        branch.Update(command.Name, command.City, command.Address, command.Phone);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
