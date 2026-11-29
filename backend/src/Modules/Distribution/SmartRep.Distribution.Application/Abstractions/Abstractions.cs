using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Distribution.Domain;
using SmartRep.Distribution.Domain.Operations;
using SmartRep.Distribution.Domain.Orders;
using SmartRep.SharedKernel.Contracts;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Distribution.Application.Abstractions;

/// <summary>جداول قناة الموزعين والوكلاء (schema: dist). نطاق البيانات: مدير المبيعات فرعه، والإدارة الشركة.</summary>
public interface IDistributionDbContext : IUnitOfWork
{
    DbSet<PartnerOrder> Orders { get; }

    DbSet<PartnerOrderLine> OrderLines { get; }

    DbSet<PartnerReceipt> Receipts { get; }

    DbSet<PartnerReceiptAllocation> Allocations { get; }

    DbSet<PartnerReturn> Returns { get; }

    DbSet<PartnerReturnLine> ReturnLines { get; }

    DbSet<Shipment> Shipments { get; }

    DbSet<PromoCampaign> Campaigns { get; }
}

/// <summary>معاملة واحدة تشمل حجز الرقم الرسمي وحفظ المستند وحركة المستودع (مثل المبيعات الميدانية).</summary>
public interface IDistributionUnitOfWork
{
    Task<Result<T>> InTransactionAsync<T>(Func<DbTransaction, Task<Result<T>>> work, CancellationToken cancellationToken);

    Task<string> NextNumberAsync(string documentType, Guid branchId, CancellationToken cancellationToken);
}

/// <summary>ساعة الشركة (اليمن UTC+3).</summary>
public sealed class DistributionClock(TimeProvider time)
{
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.AddHours(3));
}

public sealed class DistributionAccess(ICurrentUser user)
{
    public Actor Me => new(user.UserId, user.FullName ?? user.UserName ?? "—");

    public Guid? CompanyId => user.Scope.CompanyId;
}

/// <summary>الشريك وشروطه من دليل العملاء (ضمن نطاق المستخدم)، لقطةً تُثبَّت على المستند.</summary>
public sealed class PartnerProfiles(ICustomerDirectory customers)
{
    public async Task<Result<PartnerSnapshot>> GetAsync(Guid partnerId, DateOnly today, bool forNewOperation, CancellationToken cancellationToken)
    {
        var list = await customers.GetPartnersAsync([partnerId], cancellationToken);
        if (list.Count == 0)
        {
            return DistributionErrors.PartnerNotFound;
        }

        var found = list[0];

        if (forNewOperation && (!found.IsActive || (found.ContractEnd is { } end && end < today)))
        {
            return DistributionErrors.PartnerInactive;
        }

        return Snapshot(found);
    }

    public static PartnerSnapshot Snapshot(DirectoryPartner p) => new(
        p.Id, p.Code, p.Name, p.Kind, p.CompanyId, p.BranchId, p.TerritoryId, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit,
        p.Tiers.Select(t => new IncentiveTierFact(t.MinQuantity, t.BonusPercent)).ToList(), p.CreditHold);
}
