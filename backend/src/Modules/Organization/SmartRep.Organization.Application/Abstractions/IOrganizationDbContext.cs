using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Organization.Domain.Branches;
using SmartRep.Organization.Domain.Companies;
using SmartRep.Organization.Domain.Teams;
using SmartRep.Organization.Domain.Territories;

namespace SmartRep.Organization.Application.Abstractions;

/// <summary>
/// ما تحتاجه طبقة التطبيق من قاعدة البيانات، دون معرفة أنها SQL Server.
/// التنفيذ الفعلي في طبقة البنية التحتية (OrganizationDbContext)، وفي الاختبارات يمكن استبداله.
/// كل الاستعلامات هنا تمر تلقائياً بمرشح نطاق البيانات ومرشح الحذف المنطقي.
/// </summary>
public interface IOrganizationDbContext : IUnitOfWork
{
    DbSet<Company> Companies { get; }

    DbSet<Branch> Branches { get; }

    DbSet<Territory> Territories { get; }

    DbSet<Team> Teams { get; }
}
