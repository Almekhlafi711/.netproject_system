using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Customers.Domain.Partners;
using SmartRep.Customers.Domain.Prospects;

namespace SmartRep.Customers.Application.Abstractions;

/// <summary>
/// جداول وحدة العملاء. العملاء والمستهدفون والشركاء تمر استعلاماتهم بمرشح نطاق البيانات تلقائياً
/// (المندوب يرى عملاءه، المشرف عملاء فريقه، مدير المبيعات فرعه...).
/// </summary>
public interface ICustomersDbContext : IUnitOfWork
{
    DbSet<Customer> Customers { get; }

    DbSet<CustomerAssignment> CustomerAssignments { get; }

    DbSet<TargetCustomer> TargetCustomers { get; }

    DbSet<Partner> Partners { get; }
}

/// <summary>توليد رموز متسلسلة للعملاء والشركاء (C-00001، P-0001) من الخادم لا من الواجهة.</summary>
public interface ICodeGenerator
{
    Task<string> NextAsync(Guid companyId, string prefix, int digits, CancellationToken cancellationToken);
}
