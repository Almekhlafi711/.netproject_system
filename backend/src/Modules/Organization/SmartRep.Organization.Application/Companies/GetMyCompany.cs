using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Organization.Application.Companies;

/// <summary>الشركة الحالية للمستخدم (من نطاقه).</summary>
public sealed record GetMyCompanyQuery : IQuery<CompanyResponse>;

internal sealed class GetMyCompanyHandler(IOrganizationDbContext db) : IQueryHandler<GetMyCompanyQuery, CompanyResponse>
{
    public async Task<Result<CompanyResponse>> Handle(GetMyCompanyQuery query, CancellationToken cancellationToken)
    {
        // مرشح النطاق على جدول الشركات يعيد شركة المستخدم فقط
        var company = await db.Companies.AsNoTracking()
            .Select(c => new CompanyResponse(c.Id, c.Code, c.Name, c.TaxNumber, c.IsActive, c.SourceSystem, c.SyncedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        return company is null ? OrganizationErrors.CompanyNotFound : company;
    }
}
