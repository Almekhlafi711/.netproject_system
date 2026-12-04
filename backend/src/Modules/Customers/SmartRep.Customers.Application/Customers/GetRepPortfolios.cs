using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Domain;
using SmartRep.Customers.Domain.Customers;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Customers.Application.Customers;

public sealed record RepPortfolio(Guid RepId, string Name, Guid? TeamId, int Customers, int Active, decimal TotalCreditLimit);

/// <summary>مناديب الفرع ومحفظة كل منهم (عدد العملاء وإجمالي حدودهم الائتمانية)، لشاشة الإسناد والتحويل.</summary>
public sealed record GetRepPortfoliosQuery(Guid? BranchId) : IQuery<IReadOnlyList<RepPortfolio>>;

internal sealed class GetRepPortfoliosHandler(ICustomersDbContext db, IUserDirectory users, ICurrentUser currentUser)
    : IQueryHandler<GetRepPortfoliosQuery, IReadOnlyList<RepPortfolio>>
{
    public async Task<Result<IReadOnlyList<RepPortfolio>>> Handle(GetRepPortfoliosQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.Scope.CompanyId is not { } companyId)
        {
            return CustomersErrors.NoCompany;
        }

        var scope = currentUser.Scope;
        var reps = (await users.GetCompanyUsersAsync(companyId, cancellationToken))
            .Where(u => u.IsActive && u.Roles.Contains(Roles.SalesRep))
            .Where(u => scope.Level == ScopeLevel.Company
                ? query.BranchId is null || u.BranchId == query.BranchId
                : u.BranchId == scope.BranchId)
            .Where(u => scope.Level != ScopeLevel.Team || u.TeamId == scope.TeamId)
            .Where(u => scope.Level != ScopeLevel.Own || u.Id == scope.UserId)
            .ToList();

        var stats = await db.Customers.AsNoTracking()
            .Where(c => c.CurrentRepId != null)
            .GroupBy(c => c.CurrentRepId!.Value)
            .Select(g => new
            {
                RepId = g.Key,
                Count = g.Count(),
                Active = g.Count(c => c.Status == CustomerStatus.Active),
                Credit = g.Sum(c => c.CreditLimit),
            })
            .ToDictionaryAsync(x => x.RepId, cancellationToken);

        return reps
            .Select(r => stats.TryGetValue(r.Id, out var s)
                ? new RepPortfolio(r.Id, r.FullName, r.TeamId, s.Count, s.Active, s.Credit)
                : new RepPortfolio(r.Id, r.FullName, r.TeamId, 0, 0, 0))
            .OrderByDescending(r => r.Customers)
            .ToList();
    }
}
