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

// أوامر المخزون المتحرك (FR-13): الطلب ← التحميل ← الاستلام، التحويل والإرجاع، الجرد والتسوية.
// كل تغيير في رصيد يمر عبر حركة مستقلة مرتبطة بمستندها (BR-09). لا تعديل مباشر لأي رصيد.
internal sealed class LinesValidator : AbstractValidator<IReadOnlyList<QtyLine>>
{
    public LinesValidator()
    {
        RuleFor(l => l).NotEmpty().WithMessage("أضف صنفاً واحداً على الأقل.").Must(l => l.Count <= 300);
        RuleForEach(l => l).ChildRules(line => line.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).LessThanOrEqualTo(1_000_000));
    }
}
