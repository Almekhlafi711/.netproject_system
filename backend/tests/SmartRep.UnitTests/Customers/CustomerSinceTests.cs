using SmartRep.Application.Abstractions.Integration;
using SmartRep.Customers.Domain.Customers;

namespace SmartRep.UnitTests.Customers;

/// <summary>
/// F3.14 (قرار بوابة سبرنت 3، القرار 4): «جديد» = بدء التعامل مع الشركة، لا وصول السجل إلى نظامنا. بدء التعامل من مصدر
/// السجل: من المنصة يوم تفعيله، ومن مزامنة لاحقة يوم وصوله، ومن التحميل الأول لا يُعرف إلا بتاريخ موثوق، ولا يُستبدل أبداً.
/// </summary>
public sealed class CustomerSinceTests
{
    private const string Crm = "crm";
    private static readonly DateTime Arrived = new(2026, 12, 5, 9, 30, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Arrived);
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid Hq = Guid.NewGuid();

    private static CustomerSourceData Data(string code = "C-00001") =>
        new(code, "بقالة الوفاء", null, null, "صنعاء", null, null, null, 250_000, 7, PriceListId: null, Hq, IsActive: true);

    private static Customer FromErp(bool bulkLoad) => Customer.FromSource(CompanyId, "5001", Crm, Data(), Arrived.AddDays(-400), Arrived, bulkLoad).Value;

    [Fact]
    public void PlatformCustomer_StartsOnTheDayItIsActivated()
    {
        var customer = Customer.Create(
            CompanyId, Hq, "N-00001",
            new CustomerProfile("بقالة جديدة", null, CustomerSegment.Retail, null, null, null, null, null, null, null, null, null, null, null),
            100_000, 7, null, Today);

        (customer.Origin, customer.CustomerSince).ShouldBe((CustomerOrigin.Platform, (DateOnly?)Today));
    }

    [Fact]
    public void ErpCustomerAfterTheFirstLoad_StartsOnTheDayItArrives()
    {
        var customer = FromErp(bulkLoad: false);
        (customer.Origin, customer.CustomerSince).ShouldBe((CustomerOrigin.ErpIncremental, (DateOnly?)Today));
    }

    [Fact]
    public void FirstLoadCustomer_HasNoStartDate_NotItsArrivalNorItsSync()
    {
        var customer = FromErp(bulkLoad: true);
        (customer.Origin, customer.CustomerSince).ShouldBe((CustomerOrigin.BulkLoad, (DateOnly?)null));

        // كل مزامنة لاحقة تحدّث ما يملكه الـ ERP ولا تمس مصدره ولا بدء تعامله
        customer.ApplyFromSource("5001", Crm, Data(), Arrived.AddDays(1), Arrived.AddDays(30)).IsSuccess.ShouldBeTrue();
        (customer.Origin, customer.CustomerSince).ShouldBe((CustomerOrigin.BulkLoad, (DateOnly?)null));
    }

    [Fact]
    public void LinkingALocalCustomerByCode_KeepsItsPlatformStart()
    {
        var since = Today.AddMonths(-3);
        var customer = Customer.Create(
            CompanyId, Hq, "C-00001",
            new CustomerProfile("بقالة", null, CustomerSegment.Retail, null, null, null, null, null, null, null, null, null, null, null),
            0, 0, null, since);

        customer.ApplyFromSource("5001", Crm, Data(), Arrived, Arrived).IsSuccess.ShouldBeTrue();
        (customer.Origin, customer.CustomerSince).ShouldBe((CustomerOrigin.Platform, (DateOnly?)since));
    }

    [Fact]
    public void ATrustedStartDate_FillsAnUnknownOne_NeverReplacesAKnownOne_NorLiesInTheFuture()
    {
        var customer = FromErp(bulkLoad: true);
        customer.RecordCustomerSince(Today.AddDays(1), Today).Error.Code.ShouldBe("Customers.CustomerSinceInFuture");
        customer.RecordCustomerSince(Today.AddYears(-2), Today).IsSuccess.ShouldBeTrue();
        customer.CustomerSince.ShouldBe(Today.AddYears(-2));

        customer.RecordCustomerSince(Today.AddYears(-1), Today).Error.Code.ShouldBe("Customers.CustomerSinceKnown");
        FromErp(bulkLoad: false).RecordCustomerSince(Today.AddYears(-1), Today).Error.Code.ShouldBe("Customers.CustomerSinceKnown");
    }

    [Fact]
    public void BulkLoad_IsEverythingBeforeTheFirstCompletedRun_ThenWhatItCovered()
    {
        var horizon = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        // قبل أن يكتمل أول تشغيل: كل سجل من التحميل الأول
        new ReplicaContext(CompanyId, Crm, Arrived, DateTime.MaxValue).IsBulkLoad(Arrived).ShouldBeTrue();

        // بعده: ما عُدِّل في الـ ERP حتى حده (رُفض أول مرة ثم صُحح) من التحميل الأول، وما بعده تغيير جديد
        var after = new ReplicaContext(CompanyId, Crm, Arrived, horizon);
        after.IsBulkLoad(horizon).ShouldBeTrue();
        after.IsBulkLoad(horizon.AddSeconds(1)).ShouldBeFalse();

        // مسار بلا حد (اكتمل قبل F3.14 أو بلا سجلات): لا شيء بعده من التحميل الأول
        new ReplicaContext(CompanyId, Crm, Arrived).IsBulkLoad(horizon).ShouldBeFalse();
    }
}
