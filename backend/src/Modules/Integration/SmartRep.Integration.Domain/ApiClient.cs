using SmartRep.SharedKernel.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Domain;

/// <summary>نطاقات الوصول التي يُمنحها عميل خارجي؛ لا يصل إلا إلى ما مُنح صراحة.</summary>
public static class ApiScopes
{
    /// <summary>قراءة دفعات الأيام المغلقة بمستنداتها (السحب بدل الدفع).</summary>
    public const string BatchesRead = "batches.read";

    /// <summary>تأكيد استلام دفعة وترحيلها بمرجع قيدها في ERP (مرة واحدة لكل دفعة، BR-21).</summary>
    public const string BatchesAcknowledge = "batches.ack";

    public static readonly IReadOnlyList<string> All = [BatchesRead, BatchesAcknowledge];
}

public enum ApiClientStatus
{
    Active = 0,
    Revoked = 1,
}

/// <summary>
/// عميل API خارجي (نظام ERP أو غيره) يتبادل البيانات مع المنصة بمفتاح خاص به (FR-42).
/// المفتاح يظهر مرة واحدة عند إصداره ولا يُخزَّن إلا بصمته (SHA-256)؛ يُعرف في الشاشات بمقدمته فقط.
/// تدويره يُبطل السابق فوراً، والإلغاء نهائي بسببه، ولكل عميل نطاقات محددة ومدة صلاحية اختيارية.
/// </summary>
public sealed class ApiClient : AuditableAggregateRoot
{
    public const int NameMaxLength = 100;
    public const int NotesMaxLength = 300;

    private ApiClient(Guid id)
        : base(id)
    {
    }

    private ApiClient()
    {
    }

    public Guid CompanyId { get; private set; }

    public string Name { get; private set; } = null!;

    public string? Notes { get; private set; }

    /// <summary>مقدمة المفتاح الظاهرة (للتعرف عليه والبحث عنه)، لا تكفي وحدها للدخول.</summary>
    public string KeyPrefix { get; private set; } = null!;

    /// <summary>بصمة المفتاح كاملاً؛ اسمها يجعل سجل التدقيق يخفي قيمتها.</summary>
    public string SecretHash { get; private set; } = null!;

    /// <summary>النطاقات الممنوحة مفصولة بفاصلة.</summary>
    public string Scopes { get; private set; } = string.Empty;

    public ApiClientStatus Status { get; private set; }

    public DateTime? ExpiresAtUtc { get; private set; }

    /// <summary>اسم من أنشأ العميل (نسخة للعرض).</summary>
    public string CreatedByName { get; private set; } = null!;

    /// <summary>وقت إصدار المفتاح الحالي (UTC)؛ يتغير عند التدوير.</summary>
    public DateTime? KeyIssuedAtUtc { get; private set; }

    /// <summary>آخر استخدام ناجح للمفتاح (UTC).</summary>
    [NotAudited("قياس استخدام يتغير مع كل طلب ويُحدَّث مباشرة في القاعدة، لا تعديل")]
    public DateTime? LastUsedAtUtc { get; private set; }

    /// <summary>عنوان IP لآخر استخدام.</summary>
    [NotAudited("قياس استخدام يتغير مع كل طلب ويُحدَّث مباشرة في القاعدة، لا تعديل")]
    public string? LastUsedIp { get; private set; }

    /// <summary>عدد الطلبات الناجحة بهذا المفتاح.</summary>
    [NotAudited("قياس استخدام يتغير مع كل طلب ويُحدَّث مباشرة في القاعدة، لا تعديل")]
    public long UsageCount { get; private set; }

    /// <summary>وقت إلغاء العميل (UTC)؛ بعده يُرفض مفتاحه.</summary>
    public DateTime? RevokedAtUtc { get; private set; }

    /// <summary>اسم من ألغى العميل.</summary>
    public string? RevokedByName { get; private set; }

    /// <summary>سبب الإلغاء.</summary>
    public string? RevokeReason { get; private set; }

    public IReadOnlyList<string> ScopeList => Scopes.Split(',', StringSplitOptions.RemoveEmptyEntries);

    public bool IsExpired(DateTime nowUtc) => ExpiresAtUtc is { } at && at <= nowUtc;

    public bool IsUsable(DateTime nowUtc) => Status == ApiClientStatus.Active && !IsExpired(nowUtc);

    public static Result<ApiClient> Create(
        Guid companyId, string name, string? notes, IReadOnlyCollection<string> scopes, DateTime? expiresAtUtc, string keyPrefix, string secretHash,
        string by, DateTime nowUtc)
    {
        var granted = scopes.Distinct().ToList();
        if (granted.Count == 0 || granted.Any(s => !ApiScopes.All.Contains(s)))
        {
            return IntegrationErrors.InvalidScopes;
        }

        return new ApiClient(Guid.NewGuid())
        {
            CompanyId = companyId,
            Name = name.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Scopes = string.Join(',', ApiScopes.All.Where(granted.Contains)),
            Status = ApiClientStatus.Active,
            ExpiresAtUtc = expiresAtUtc,
            KeyPrefix = keyPrefix,
            SecretHash = secretHash,
            KeyIssuedAtUtc = nowUtc,
            CreatedByName = by,
        };
    }

    /// <summary>مفتاح جديد يحل محل السابق فوراً (عند تسرّبه أو دورياً).</summary>
    public Result RotateKey(string keyPrefix, string secretHash, DateTime nowUtc)
    {
        if (Status == ApiClientStatus.Revoked)
        {
            return Result.Failure(IntegrationErrors.ClientRevoked);
        }

        KeyPrefix = keyPrefix;
        SecretHash = secretHash;
        KeyIssuedAtUtc = nowUtc;
        return Result.Success();
    }

    public Result Revoke(string reason, string by, DateTime nowUtc)
    {
        if (Status == ApiClientStatus.Revoked)
        {
            return Result.Failure(IntegrationErrors.ClientRevoked);
        }

        Status = ApiClientStatus.Revoked;
        RevokedAtUtc = nowUtc;
        RevokedByName = by;
        RevokeReason = reason.Trim();
        return Result.Success();
    }
}
