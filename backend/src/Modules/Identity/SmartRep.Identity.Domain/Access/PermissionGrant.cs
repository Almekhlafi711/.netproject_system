using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Primitives;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Identity.Domain.Access;

/// <summary>حالة الصلاحية الإضافية.</summary>
public enum PermissionGrantStatus
{
    /// <summary>سارية (ما لم تتجاوز تاريخ انتهائها).</summary>
    Active,

    /// <summary>سحبها مانح قبل انتهائها.</summary>
    Revoked,

    /// <summary>انتهت مدتها.</summary>
    Expired,
}

/// <summary>
/// صلاحية إضافية تُمنح لموظف بعينه فوق صلاحيات وظيفته الأساسية (ADR-0006). يمنحها مسؤول النظام أو المدير العام
/// بسبب مكتوب ومدة اختيارية، ويسحبها أيٌّ منهما بسبب كذلك. لا تُعدَّل ولا تُحذف: كل منح سجل مستقل يبقى أثراً
/// يبيّن من منح ماذا لمن ولماذا ومتى انتهى، وإعادة المنح بعد السحب أو الانتهاء سجل جديد.
/// </summary>
public sealed class PermissionGrant : AggregateRoot, IAuditable
{
    public const int PermissionMaxLength = 100;
    public const int ReasonMinLength = 5;
    public const int ReasonMaxLength = 300;
    public const int NameMaxLength = 150;

    private PermissionGrant(Guid id)
        : base(id)
    {
    }

    private PermissionGrant()
    {
    }

    /// <summary>شركة الموظف الممنوح.</summary>
    public Guid CompanyId { get; private set; }

    /// <summary>الموظف الممنوح الصلاحية.</summary>
    public Guid UserId { get; private set; }

    /// <summary>رمز الصلاحية الممنوحة من فهرس الصلاحيات.</summary>
    public string Permission { get; private set; } = null!;

    /// <summary>سبب المنح كما كتبه المانح (إلزامي).</summary>
    public string Reason { get; private set; } = null!;

    /// <summary>مسؤول النظام أو المدير العام الذي منح الصلاحية.</summary>
    public Guid GrantedById { get; private set; }

    /// <summary>اسم المانح وقت المنح.</summary>
    public string GrantedByName { get; private set; } = null!;

    /// <summary>وقت المنح (UTC).</summary>
    public DateTime GrantedAtUtc { get; private set; }

    /// <summary>نهاية المدة (UTC)؛ فارغ = حتى تُسحب.</summary>
    public DateTime? ExpiresAtUtc { get; private set; }

    /// <summary>الحالة المخزنة. «سارية» بعد تجاوز نهاية مدتها تُعامل منتهية فوراً، وتُسجَّل منتهية في المهمة الدورية.</summary>
    public PermissionGrantStatus Status { get; private set; }

    /// <summary>وقت انتهاء سريانها فعلاً، بالسحب أو بانتهاء المدة (UTC).</summary>
    public DateTime? EndedAtUtc { get; private set; }

    /// <summary>من سحب الصلاحية.</summary>
    public Guid? RevokedById { get; private set; }

    /// <summary>اسم من سحب الصلاحية وقت السحب.</summary>
    public string? RevokedByName { get; private set; }

    /// <summary>سبب السحب (إلزامي عند السحب).</summary>
    public string? RevokeReason { get; private set; }

    public DateTime CreatedAtUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTime? ModifiedAtUtc { get; set; }

    public Guid? ModifiedBy { get; set; }

    /// <summary>هل تمنح الصلاحية الآن: سارية ولم تتجاوز نهاية مدتها.</summary>
    public bool IsEffective(DateTime nowUtc) => Status == PermissionGrantStatus.Active && (ExpiresAtUtc is null || ExpiresAtUtc > nowUtc);

    /// <summary>الحالة كما يراها المستخدم الآن (السارية المتجاوزة لمدتها منتهية ولو لم تسجلها المهمة الدورية بعد).</summary>
    public PermissionGrantStatus StatusAt(DateTime nowUtc) =>
        Status == PermissionGrantStatus.Active && ExpiresAtUtc <= nowUtc ? PermissionGrantStatus.Expired : Status;

    public static Result<PermissionGrant> Issue(
        Guid companyId, Guid userId, string permission, string reason, DateTime? expiresAtUtc,
        Guid grantedById, string grantedByName, DateTime nowUtc)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length is < ReasonMinLength or > ReasonMaxLength)
        {
            return IdentityErrors.GrantReasonRequired;
        }

        if (expiresAtUtc is { } expires && expires <= nowUtc)
        {
            return IdentityErrors.GrantExpiryInPast;
        }

        return new PermissionGrant(SequentialGuid.New())
        {
            CompanyId = companyId,
            UserId = userId,
            Permission = permission,
            Reason = trimmed,
            GrantedById = grantedById,
            GrantedByName = grantedByName,
            GrantedAtUtc = nowUtc,
            ExpiresAtUtc = expiresAtUtc,
            Status = PermissionGrantStatus.Active,
        };
    }

    /// <summary>السحب قبل انتهاء المدة، بسبب. المنتهية أو المسحوبة لا تُسحب مرة أخرى.</summary>
    public Result Revoke(Guid revokedById, string revokedByName, string reason, DateTime nowUtc)
    {
        if (!IsEffective(nowUtc))
        {
            return Result.Failure(IdentityErrors.GrantNotActive);
        }

        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length is < ReasonMinLength or > ReasonMaxLength)
        {
            return Result.Failure(IdentityErrors.RevokeReasonRequired);
        }

        Status = PermissionGrantStatus.Revoked;
        EndedAtUtc = nowUtc;
        RevokedById = revokedById;
        RevokedByName = revokedByName;
        RevokeReason = trimmed;
        return Result.Success();
    }

    /// <summary>تسجيل انتهاء المدة. يُعيد false إن لم تنتهِ بعد أو لم تكن سارية.</summary>
    public bool Expire(DateTime nowUtc)
    {
        if (Status != PermissionGrantStatus.Active || ExpiresAtUtc is not { } expires || expires > nowUtc)
        {
            return false;
        }

        Status = PermissionGrantStatus.Expired;
        EndedAtUtc = expires;
        return true;
    }
}
