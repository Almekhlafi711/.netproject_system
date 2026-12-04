using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Governance.Application.Policies;

// السياسات القابلة للتهيئة (FR-40): يرى كلٌّ سياسات الفئات التي يضبطها وحدها (F2.7).

public sealed record PolicyResponse(
    string Key, string Value, string ValueType, string Category, string Description, decimal? MinValue, decimal? MaxValue);

public sealed record GetPoliciesQuery(string? Category) : IQuery<IReadOnlyList<PolicyResponse>>;

internal sealed class GetPoliciesHandler(IGovernanceDbContext db, ICurrentUser user) : IQueryHandler<GetPoliciesQuery, IReadOnlyList<PolicyResponse>>
{
    public async Task<Result<IReadOnlyList<PolicyResponse>>> Handle(GetPoliciesQuery query, CancellationToken cancellationToken)
    {
        var mine = PolicyOwnership.CategoriesOf(user.HasPermission);
        var policies = db.SystemPolicies.AsNoTracking().Where(p => mine.Contains(p.Category));
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            policies = policies.Where(p => p.Category == query.Category);
        }

        var items = await policies
            .OrderBy(p => p.Category).ThenBy(p => p.Key)
            .Select(p => new PolicyResponse(p.Key, p.Value, p.ValueType.ToString(), p.Category, p.Description, p.MinValue, p.MaxValue))
            .ToListAsync(cancellationToken);

        return items;
    }
}
