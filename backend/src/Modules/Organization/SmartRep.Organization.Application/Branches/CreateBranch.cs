using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.Organization.Domain.Branches;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Branches;

// ============================================================================
// حالة الاستخدام: إنشاء فرع جديد (FR-01)
// كل ما يخص هذه العملية في ملف واحد (Vertical Slice): الأمر، قواعد التحقق، المعالج.
// ============================================================================

/// <summary>طلب إنشاء فرع. الشركة تُؤخذ من نطاق المستخدم لا من الطلب، فلا يستطيع إنشاء فرع لشركة أخرى.</summary>
public sealed record CreateBranchCommand(string Code, string Name, string? City, string? Address, string? Phone)
    : ICommand<Guid>;

internal sealed class CreateBranchValidator : AbstractValidator<CreateBranchCommand>
{
    public CreateBranchValidator()
    {
        RuleFor(c => c.Code)
            .NotEmpty().WithMessage("رمز الفرع مطلوب.")
            .MaximumLength(CodeFormat.MaxLength).WithMessage($"رمز الفرع لا يتجاوز {CodeFormat.MaxLength} حرفاً.")
            // الرمز يدخل في أرقام المستندات الرسمية، فنقصره على حروف لاتينية وأرقام وشرطة
            .Matches("^[A-Za-z0-9-]+$").WithMessage("رمز الفرع يقبل الحروف اللاتينية والأرقام والشرطة فقط.");

        RuleFor(c => c.Name)
            .NotEmpty().WithMessage("اسم الفرع مطلوب.")
            .MaximumLength(150).WithMessage("اسم الفرع لا يتجاوز 150 حرفاً.");

        RuleFor(c => c.City).MaximumLength(100);
        RuleFor(c => c.Address).MaximumLength(300);
        RuleFor(c => c.Phone).MaximumLength(30);
    }
}

internal sealed class CreateBranchHandler(IOrganizationDbContext db, ICurrentUser currentUser)
    : ICommandHandler<CreateBranchCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateBranchCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return Error.Forbidden("Org.NoCompanyScope", "حسابك غير مرتبط بشركة، فلا يمكنك إنشاء فروع.");
        }

        // فحص تكرار الرمز على مستوى الشركة كلها، لا ضمن نطاق المستخدم فقط،
        // لذا نعطّل مرشح النطاق هنا ونُبقي مرشح الحذف المنطقي
        var code = CodeFormat.Normalize(command.Code);
        var exists = await db.Branches
            .IgnoreQueryFilters([QueryFilters.DataScope])
            .AnyAsync(b => b.CompanyId == companyId && b.Code == code, cancellationToken);

        if (exists)
        {
            return OrganizationErrors.DuplicateCode("فرع", code);
        }

        var branch = Branch.Create(companyId, command.Code, command.Name, command.City, command.Address, command.Phone);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(cancellationToken);

        return branch.Id;
    }
}
