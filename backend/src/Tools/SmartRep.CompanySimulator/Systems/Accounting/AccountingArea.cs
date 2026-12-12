using Microsoft.AspNetCore.Http.HttpResults;
using SmartRep.CompanySimulator.Contract;

namespace SmartRep.CompanySimulator.Systems.Accounting;

/// <summary>ملف الشركة بصيغة العقد v1.</summary>
public sealed record CompanyDto(string ExternalId, string Code, string Name, string? TaxNumber, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>فرع بصيغة العقد v1، برمز مركز تكلفته.</summary>
public sealed record BranchDto(
    string ExternalId, string Code, string Name, string? City, string? Address, string? Phone, string? CostCenterCode, bool IsActive, DateTime ModifiedAtUtc);

/// <summary>تعديل يجريه «محاسب الشركة» على ملف الشركة.</summary>
public sealed record CompanyChange(string? Code, string? Name, string? TaxNumber);

/// <summary>تعديل يجريه «محاسب الشركة» على فرع (لمحاكاة ما يحدث في الـ ERP: إعادة تسمية، تغيير مركز تكلفة، إيقاف).</summary>
public sealed record BranchChange(string? Name, string? CostCenterCode, bool? IsActive);

/// <summary>
/// بيانات مجال المحاسبة في الـ ERP المحاكي (ADR-0007): شركة توزيع بثلاثة فروع، لكل فرع مركز تكلفة. في الذاكرة، وكل
/// تعديل يرفع وقت تعديل السجل فيصل في المزامنة التالية كما يحدث في نظام حقيقي.
/// </summary>
public sealed class AccountingStore
{
    private static readonly DateTime Origin = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Lock _gate = new();
    private readonly List<BranchDto> _branches =
    [
        new("10", "HQ", "المركز الرئيسي - صنعاء", "صنعاء", "شارع الزبيري", "+967-1-200100", "CC-100", true, Origin.AddMinutes(1)),
        new("20", "ADN", "فرع عدن", "عدن", "المعلا - الشارع الرئيسي", "+967-2-240200", "CC-200", true, Origin.AddMinutes(2)),
        new("30", "TAZ", "فرع تعز", "تعز", "شارع جمال", "+967-4-250300", "CC-300", true, Origin.AddMinutes(3)),
    ];

    private DateTime _lastModified = Origin.AddMinutes(3);

    public CompanyDto Company { get; private set; } = new("1", "DEMO", "شركة التوزيع التجريبية", "300-555-0001", true, Origin);

    public IReadOnlyList<BranchDto> Branches
    {
        get
        {
            lock (_gate)
            {
                return [.. _branches];
            }
        }
    }

    /// <summary>تعديل ملف الشركة كما يفعله محاسبها في الـ ERP.</summary>
    public CompanyDto ChangeCompany(string? code, string? name, string? taxNumber)
    {
        lock (_gate)
        {
            Company = Company with
            {
                Code = code ?? Company.Code,
                Name = name ?? Company.Name,
                TaxNumber = taxNumber ?? Company.TaxNumber,
                ModifiedAtUtc = NextModified(),
            };
            return Company;
        }
    }

    /// <summary>يضيف فرعاً جديداً أو يعدّل قائماً برمزه؛ يعيد السجل بعد التعديل أو null إن لم يوجد ولم تكفِ البيانات لإنشائه.</summary>
    public BranchDto? Change(string code, BranchChange change)
    {
        lock (_gate)
        {
            var index = _branches.FindIndex(b => string.Equals(b.Code, code, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                if (change.Name is null)
                {
                    return null;
                }

                var created = new BranchDto(
                    (_branches.Count * 10 + 10).ToString(System.Globalization.CultureInfo.InvariantCulture), code.ToUpperInvariant(), change.Name,
                    null, null, null, change.CostCenterCode, change.IsActive ?? true, NextModified());
                _branches.Add(created);
                return created;
            }

            var current = _branches[index];
            var updated = current with
            {
                Name = change.Name ?? current.Name,
                CostCenterCode = change.CostCenterCode ?? current.CostCenterCode,
                IsActive = change.IsActive ?? current.IsActive,
                ModifiedAtUtc = NextModified(),
            };
            _branches[index] = updated;
            return updated;
        }
    }

    // وقت تعديل متزايد دائماً (لا يتساوى تعديلان)، كما يضمنه نظام حقيقي بساعته
    private DateTime NextModified()
    {
        var now = DateTime.UtcNow;
        _lastModified = now > _lastModified ? now : _lastModified.AddMilliseconds(1);
        return _lastModified;
    }
}

/// <summary>مسارات مجال المحاسبة: الشركة والفروع وأرصدة الذمم بترقيم «ما تغيّر»، والرصيد اللحظي لعميل.</summary>
public static class AccountingArea
{
    public static void Map(RouteGroupBuilder accounting, RouteGroupBuilder control)
    {
        accounting.MapGet("company", (DateTime? changedSince, string? cursor, int? limit, AccountingStore store) =>
                ChangeFeed.Respond([store.Company], c => c.ModifiedAtUtc, c => c.ExternalId, changedSince, cursor, limit))
            .WithName("GetCompany")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("ملف الشركة (سجل واحد)");

        accounting.MapGet("branches", (DateTime? changedSince, string? cursor, int? limit, AccountingStore store) =>
                ChangeFeed.Respond(store.Branches, b => b.ModifiedAtUtc, b => b.ExternalId, changedSince, cursor, limit))
            .WithName("GetBranches")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("الفروع برموز مراكز تكلفتها");

        accounting.MapGet("receivables", (DateTime? changedSince, string? cursor, int? limit, ReceivablesStore store) =>
                ChangeFeed.Respond(store.All, r => r.ModifiedAtUtc, r => r.ExternalId, changedSince, cursor, limit))
            .WithName("GetReceivables")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("أرصدة ذمم العملاء (ما تغيّر): المعرّف معرّف العميل، والرصيد يشمل ما رُحّل حتى asOfUtc");

        accounting.MapGet("customer-balances/{customerExternalId}", Results<Ok<CustomerBalanceDto>, ProblemHttpResult> (string customerExternalId, ReceivablesStore store) =>
                store.Live(customerExternalId) is { } balance
                    ? TypedResults.Ok(balance)
                    : TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "خادم المحاسبة لا يجيب",
                        detail: "تعذّر حساب الرصيد الآن؛ أعد المحاولة لاحقاً."))
            .WithName("GetCustomerBalance")
            .WithSummary("الرصيد اللحظي لعميل: يشمل كل ما رُحّل حتى asOfUtc (الآن)");

        control.MapPut("accounting/receivables/{customerExternalId}", (string customerExternalId, ReceivableChange change, ReceivablesStore store) =>
                Results.Ok(store.Change(customerExternalId, change)))
            .WithSummary("محاكاة تعديل ذمة عميل (رصيد جديد) أو تعطّل الاستعلام اللحظي عنه");

        control.MapPut("accounting/company", (CompanyChange change, AccountingStore store) =>
                Results.Ok(store.ChangeCompany(change.Code, change.Name, change.TaxNumber)))
            .WithSummary("محاكاة تعديل محاسب الشركة لملفها (الاسم، الرقم الضريبي)");

        control.MapPut("accounting/branches/{code}", (string code, BranchChange change, AccountingStore store) =>
                store.Change(code, change) is { } branch ? Results.Ok(branch) : Results.NotFound())
            .WithSummary("محاكاة تعديل محاسب الشركة لفرع أو إضافته (إعادة تسمية، مركز تكلفة، إيقاف)");
    }
}
