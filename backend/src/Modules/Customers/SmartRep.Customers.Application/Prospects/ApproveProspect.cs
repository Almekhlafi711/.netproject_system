using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Prospects;

/// <summary>
/// اعتماد المستهدف وتحويله إلى عميل نشط بشروطه الائتمانية، مع إسناده اختيارياً للمندوب الذي رفعه
/// (من استقطب العميل أولى بخدمته). العملية كلها في معاملة واحدة: إما يُنشأ العميل ويُعلَّم المستهدف، أو لا شيء.
/// </summary>
public sealed record ApproveProspectCommand(
    Guid Id, decimal CreditLimit, int PaymentTermDays, Guid? PriceListId, bool AssignToSubmitter, string? Note) : ICommand<Guid>;

internal sealed class ApproveProspectValidator : AbstractValidator<ApproveProspectCommand>
{
    public ApproveProspectValidator()
    {
        RuleFor(c => c.CreditLimit).GreaterThanOrEqualTo(0).WithMessage("الحد الائتماني لا يكون سالباً.");
        RuleFor(c => c.PaymentTermDays).InclusiveBetween(0, 365).WithMessage("أجل السداد بين 0 و365 يوماً.");
        RuleFor(c => c.Note).MaximumLength(500);
    }
}

internal sealed class ApproveProspectHandler(
    ICustomersDbContext db, ICurrentUser currentUser, RepLookup reps, ICatalogDirectory catalog, ICodeGenerator codes, TimeProvider time)
    : ICommandHandler<ApproveProspectCommand, Guid>
{
    /// <summary>
    /// بادئة رمز العميل المفتوح من مستهدف (N-00001) غير بادئة رموز العملاء في عقد الـ ERP (C-)، فلا يربطه الربط بالرمز بعميل
    /// آخر هناك؛ حتى يصير الاعتماد طلب إنشاء في الـ ERP يعود منه العميل برمزه (F3.7).
    /// </summary>
    internal const string LocalCustomerCodePrefix = "N";

    public async Task<Result<Guid>> Handle(ApproveProspectCommand command, CancellationToken cancellationToken)
    {
        var prospect = await db.TargetCustomers.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (prospect is null)
        {
            return CustomersErrors.ProspectNotFound;
        }

        // BR-02 أولاً، قبل إنشاء أي شيء
        var reviewable = prospect.EnsureReviewable(currentUser.UserId);
        if (reviewable.IsFailure)
        {
            return reviewable.Error;
        }

        if (command.PriceListId is { } priceListId && await catalog.GetPriceListAsync(priceListId, cancellationToken) is not { IsActive: true })
        {
            return CustomersErrors.PriceListNotFound;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var code = await codes.NextAsync(prospect.CompanyId, LocalCustomerCodePrefix, 5, cancellationToken);
        var customer = Customer.Create(prospect.CompanyId, prospect.BranchId, code, prospect.ToProfile(),
            command.CreditLimit, command.PaymentTermDays, command.PriceListId, DateOnly.FromDateTime(now), prospect.Id);

        if (command.AssignToSubmitter)
        {
            // يُسند للمندوب الرافع فقط إن كان مندوب مبيعات نشطاً في الفرع؛ وإلا يبقى العميل بلا إسناد
            var rep = await reps.FindAsync(prospect.SubmittedById, prospect.BranchId, cancellationToken);
            if (rep.IsSuccess)
            {
                customer.AssignTo(rep.Value, DateOnly.FromDateTime(now), now, "من استقطب العميل يخدمه",
                    DebtResponsibility.PreviousRep, currentUser.UserId, Actor.NameOf(currentUser));
            }
        }

        var approved = prospect.Approve(currentUser.UserId, Actor.NameOf(currentUser), customer.Id, command.Note, now);
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }
}
