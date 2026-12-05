using System.Net;
using System.Net.Http.Json;
using SmartRep.Integration.Application.Sync;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// F3.6 (ADR-0009): العملاء نسخة من مجال العملاء في الـ ERP. ما يملكه الـ ERP (الاسم، الحد الائتماني، الأجل، قائمة الأسعار،
/// الفرع، الحالة) يصل بالمزامنة ولا يُكتب هنا؛ وما تملكه المنصة (الموقع ونطاقه، الشريحة، المنطقة، الملاحظات، الإسناد، إيقاف
/// البيع الآجل الميداني D3.2) لا تمسه المزامنة. والعميل المحلي القائم يُربط بمقابله بالرمز دون فقد شيء.
/// كل اختبار يعمل على عملاء يضيفهم «في الـ ERP» برموز خاصة به، فلا يمس بيانات العرض.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerReplicaTests(SmartRepApiFactory factory)
{
    private const string Feed = SyncFeedCatalog.Names.Customers;

    private sealed record Page<T>(List<T> Items, int TotalCount);

    private sealed record CustomerItem(Guid Id, string Code, string Name, Guid? CurrentRepId, Guid? TerritoryId);

    private sealed record CustomerDetail(
        Guid Id, string Code, string Name, string Status, string Segment, Guid BranchId, Guid? TerritoryId, string? ContactPerson,
        decimal? Latitude, decimal? Longitude, int? GeofenceMeters, string? Notes, decimal CreditLimit, int PaymentTermDays,
        string? PriceListName, Guid? CurrentRepId, string? SourceSystem, DateTime? SyncedAtUtc, bool CreditHold, string? CreditHoldReason,
        DateOnly? CustomerSince, string Origin);

    private sealed record Rep(Guid RepId, string Name, int Customers);

    private static object ErpCustomer(string name, decimal credit = 500_000, int days = 15, string branch = "HQ", bool? active = null) =>
        new { name, creditLimit = credit, paymentTermDays = days, priceListCode = "RTL", branchCode = branch, isActive = active };

    private static async Task<CustomerDetail> FindAsync(HttpClient client, string code, CancellationToken ct)
    {
        var page = (await client.GetFromJsonAsync<Page<CustomerItem>>($"/api/v1/crm/customers?search={code}&pageSize=5", ct))!;
        var item = page.Items.ShouldHaveSingleItem();
        return (await client.GetFromJsonAsync<CustomerDetail>($"/api/v1/crm/customers/{item.Id}", ct))!;
    }

    private static async Task<Guid> TerritoryOfAsync(HttpClient manager, CancellationToken ct)
    {
        var page = (await manager.GetFromJsonAsync<Page<CustomerItem>>("/api/v1/crm/customers?pageSize=50", ct))!;
        return page.Items.First(c => c.TerritoryId is not null).TerritoryId!.Value;
    }

    [Fact]
    public async Task ErpChangesNameAndCredit_LocationScopeAndAssignmentStay()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        await factory.ErpChangeAsync("crm/customers/C-09101", ErpCustomer("عميل اختبار النسخة"), ct);

        (await factory.SyncAsync(Feed, ct)).Created.ShouldBeGreaterThanOrEqualTo(1);

        var arrived = await FindAsync(manager, "C-09101", ct);
        (arrived.Name, arrived.CreditLimit, arrived.PaymentTermDays, arrived.Status, arrived.SourceSystem)
            .ShouldBe(("عميل اختبار النسخة", 500_000m, 15, "Active", "crm"));
        arrived.PriceListName.ShouldNotBeNull();
        arrived.SyncedAtUtc.ShouldNotBeNull();

        // ما تملكه المنصة: الموقع ونطاقه والشريحة والمنطقة والملاحظات، ثم الإسناد
        var territory = await TerritoryOfAsync(manager, ct);
        var profile = new
        {
            segment = "Supermarket", territoryId = territory, contactPerson = "مدير الفرع", latitude = 15.3912m, longitude = 44.2041m,
            geofenceMeters = 120, notes = "يُزار صباحاً",
        };
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{arrived.Id}/field-profile", profile, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rep1 = (await manager.GetFromJsonAsync<List<Rep>>("/api/v1/crm/assignments/reps", ct))!.First(r => r.Name == "أحمد الشامي");
        (await manager.PostAsJsonAsync("/api/v1/crm/assignments",
            new { customerIds = new[] { arrived.Id }, repId = rep1.RepId, debtResponsibility = "PreviousRep", reason = "منطقته" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        // معيار القبول: الـ ERP يعدّل الاسم والحد الائتماني
        await factory.ErpChangeAsync("crm/customers/C-09101", new { name = "عميل اختبار النسخة (اسم جديد)", creditLimit = 750_000m }, ct);
        (await factory.SyncAsync(Feed, ct)).Updated.ShouldBeGreaterThanOrEqualTo(1);

        var changed = await FindAsync(manager, "C-09101", ct);
        changed.Id.ShouldBe(arrived.Id);
        (changed.Name, changed.CreditLimit).ShouldBe(("عميل اختبار النسخة (اسم جديد)", 750_000m));
        (changed.Segment, changed.TerritoryId, changed.ContactPerson, changed.Latitude, changed.Longitude, changed.GeofenceMeters, changed.Notes)
            .ShouldBe(("Supermarket", (Guid?)territory, "مدير الفرع", 15.3912m, 44.2041m, 120, "يُزار صباحاً"));
        changed.CurrentRepId.ShouldBe(rep1.RepId);

        var rep = await factory.CreateClientForAsync("rep1");
        (await rep.GetAsync($"/api/v1/crm/customers/{arrived.Id}", ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // المزامنة مرة أخرى لا تكرر العميل ولا تغيّره
        var again = await factory.SyncAsync(Feed, ct);
        (again.Created, again.Updated).ShouldBe((0, 0));
    }

    [Fact]
    public async Task LocalCustomer_IsLinkedByCode_KeepingItsIdAndFieldData()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");

        // عميل فُتح محلياً قبل الربط (كما كان قبل سبرنت 3) بموقعه، وبدأ التعامل معه في المنصة يوم فُتح (F3.14)
        var localId = Guid.NewGuid();
        var since = new DateOnly(2025, 3, 10);
        await ErpSync.ExecuteSqlAsync(
            $"""
             INSERT INTO crm.Customers (Id, CompanyId, BranchId, Code, Name, Segment, Status, CreditLimit, PaymentTermDays, CreditHold,
                                        Latitude, Longitude, Notes, IsDeleted, CreatedAtUtc, Origin, CustomerSince)
             SELECT '{localId}', CompanyId, BranchId, 'C-09102', N'اسم محلي قديم', 'Retail', 'Active', 1000, 0, 0,
                    15.35, 44.20, N'ملاحظة ميدانية', 0, SYSUTCDATETIME(), 'Platform', '{since:yyyy-MM-dd}'
             FROM crm.Customers WHERE Code = 'C-00001'
             """, ct);

        await factory.ErpChangeAsync("crm/customers/C-09102", ErpCustomer("عميل مربوط بالرمز", credit: 900_000), ct);
        await factory.SyncAsync(Feed, ct);

        var linked = await FindAsync(manager, "C-09102", ct);
        linked.Id.ShouldBe(localId);
        (linked.Name, linked.CreditLimit, linked.SourceSystem).ShouldBe(("عميل مربوط بالرمز", 900_000m, "crm"));
        (linked.Latitude, linked.Longitude, linked.Notes).ShouldBe((15.35m, 44.20m, "ملاحظة ميدانية"));
        (linked.Origin, linked.CustomerSince).ShouldBe(("Platform", (DateOnly?)since)); // الربط لا يجعله من الـ ERP ولا يغيّر بدء تعامله
    }

    [Fact]
    public async Task ErpDeactivation_StopsTheCustomer_AndAnUnknownBranchIsRejectedUntilFixed()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");

        await factory.ErpChangeAsync("crm/customers/C-09103", ErpCustomer("عميل يوقفه الـ ERP"), ct);
        await factory.SyncAsync(Feed, ct);
        await factory.ErpChangeAsync("crm/customers/C-09103", new { isActive = false }, ct);
        (await factory.SyncAsync(Feed, ct)).Deactivated.ShouldBe(1);
        (await FindAsync(manager, "C-09103", ct)).Status.ShouldBe("Suspended");

        // رمز فرع لا يقابل فرعاً عندنا: سجل مرفوض في تقرير المزامنة، لا عميل بلا فرع
        await factory.ErpChangeAsync("crm/customers/C-09104", ErpCustomer("عميل بفرع مجهول", branch: "NOPE"), ct);
        (await factory.SyncAsync(Feed, ct)).Failed.ShouldBe(1);
        (await manager.GetFromJsonAsync<Page<CustomerItem>>("/api/v1/crm/customers?search=C-09104", ct))!.TotalCount.ShouldBe(0);

        // يُصحَّح في الـ ERP فيصل في التشغيل التالي (لم تتجاوزه نقطة المزامنة)
        await factory.ErpChangeAsync("crm/customers/C-09104", new { branchCode = "HQ" }, ct);
        var fixedRun = await factory.SyncAsync(Feed, ct);
        (fixedRun.Created, fixedRun.Failed).ShouldBe((1, 0));
    }

    [Fact]
    public async Task ErpOwnedFields_CannotBeWritten_AndLocalFieldsHaveTheirOwnEndpoints_D3_2()
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = await factory.CreateClientForAsync("salesmgr");
        var rep = await factory.CreateClientForAsync("rep1");
        await factory.ErpChangeAsync("crm/customers/C-09105", ErpCustomer("عميل الحقول المحلية"), ct);
        await factory.SyncAsync(Feed, ct);
        var customer = await FindAsync(manager, "C-09105", ct);

        // لا إنشاء ولا تعديل لما يملكه الـ ERP
        (await manager.PostAsJsonAsync("/api/v1/crm/customers", new { profile = new { name = "يدوي" } }, ct)).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}", new { name = "يدوي" }, ct)).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/credit", new { creditLimit = 1, paymentTermDays = 1 }, ct)).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/status", new { status = "Suspended", reason = "يدوي" }, ct)).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);

        // الحقول المحلية: لمدير المبيعات، بقواعدها
        var valid = new { segment = "Retail", latitude = 15.3m, longitude = 44.2m, geofenceMeters = 100 };
        (await rep.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/field-profile", valid, ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/field-profile", new { segment = "Retail", latitude = 15.3m }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/field-profile", valid, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // إيقاف البيع الآجل الميداني (D3.2): بسبب، ويُرفع
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/credit-hold", new { hold = true, reason = " " }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await rep.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/credit-hold", new { hold = true, reason = "شيك مرتجع" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/credit-hold", new { hold = true, reason = "شيك مرتجع" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var held = await FindAsync(manager, "C-09105", ct);
        (held.CreditHold, held.CreditHoldReason, held.Latitude).ShouldBe((true, "شيك مرتجع", 15.3m));

        // المزامنة لا ترفع الإيقاف المحلي
        await factory.ErpChangeAsync("crm/customers/C-09105", new { creditLimit = 999_000m }, ct);
        await factory.SyncAsync(Feed, ct);
        (await FindAsync(manager, "C-09105", ct)).CreditHold.ShouldBeTrue();

        (await manager.PutAsJsonAsync($"/api/v1/crm/customers/{customer.Id}/credit-hold", new { hold = false }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FindAsync(manager, "C-09105", ct)).CreditHold.ShouldBeFalse();
    }
}
