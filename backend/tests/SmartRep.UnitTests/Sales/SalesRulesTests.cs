using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Pricing;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;

namespace SmartRep.UnitTests.Sales;

/// <summary>قواعد البيع والتحصيل والمرتجع على مستوى النطاق (بلا قاعدة بيانات).</summary>
public sealed class SalesRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 10);
    private static readonly DateTime Now = new(2026, 10, 10, 7, 0, 0, DateTimeKind.Utc);
    private static readonly SellerSnapshot Rep = new(Guid.NewGuid(), "أحمد", Guid.NewGuid());

    private static readonly PriceInfo Milk = new(Guid.NewGuid(), "DRY-001", "حليب", "ألبان", "كرتون", 10_000, 9_000, 5, 7_000);
    private static readonly PriceInfo Rice = new(Guid.NewGuid(), "FOD-001", "أرز", "مواد غذائية", "كيس", 20_000, 18_000, 0, 15_000);

    private static CustomerSnapshot Customer(decimal limit = 100_000, int days = 30) =>
        new(Guid.NewGuid(), "C-00001", "بقالة", Guid.NewGuid(), Guid.NewGuid(), null, limit, days);

    private static Invoice Create(CustomerSnapshot customer, PaymentType pay, params PricedLine[] lines) =>
        Invoice.Create(customer, Rep, pay, lines, (null, null), 0, 5, null, null, Today, null).Value;

    [Fact]
    public void Pricing_AppliesBestQuantityRule_ThenManualDiscount_ThenTax()
    {
        QuantityRule[] rules = [new("ألبان 10+", "Category", "ألبان", null, 10, 3), new("الكل 20+", "AllProducts", null, null, 20, 2)];

        var line = PricingEngine.Price(Milk, 10, 2, rules);

        line.AutoDiscountPercent.ShouldBe(3);
        line.DiscountPercent.ShouldBe(5);
        line.UnitPrice.ShouldBe(9_500);
        line.NetAmount.ShouldBe(95_000);
        line.TaxAmount.ShouldBe(4_750);
        line.LineTotal.ShouldBe(99_750);
        line.CostAmount.ShouldBe(70_000); // BR-15: التكلفة المثبّتة
        line.BelowMinPrice.ShouldBeFalse();
    }

    [Fact]
    public void BelowMinPrice_IsRejectedEvenWithApproval_BR05()
    {
        var line = PricingEngine.Price(Milk, 1, 15, []);

        var created = Invoice.Create(Customer(), Rep, PaymentType.Cash, [line], (null, null), 0, 50, null, null, Today, null);

        created.IsFailure.ShouldBeTrue();
        created.Error.Code.ShouldBe("BR-05.BelowMinPrice");

        // F3.13: رسالة الرفض تذكر الحد الأدنى وحده، لا تكلفة الصنف (7,000) التي لا يراها المندوب
        created.Error.Message.ShouldContain("9,000");
        created.Error.Message.ShouldNotContain("7,000");
    }

    [Fact]
    public void CreditBeyondLimit_OrDiscountBeyondPolicy_RequiresApproval_BR06()
    {
        var overLimit = Create(Customer(limit: 50_000), PaymentType.Credit, PricingEngine.Price(Rice, 3, 0, []));
        overLimit.ApprovalReasons.ShouldBe(ApprovalReasons.CreditLimit);

        var cashSameAmount = Create(Customer(limit: 50_000), PaymentType.Cash, PricingEngine.Price(Rice, 3, 0, []));
        cashSameAmount.ApprovalReasons.ShouldBe(ApprovalReasons.None);

        var bigDiscount = Create(Customer(), PaymentType.Cash, PricingEngine.Price(Rice, 1, 8, []));
        bigDiscount.ApprovalReasons.ShouldBe(ApprovalReasons.Discount);
        bigDiscount.Number.ShouldBeNull();
    }

    [Fact]
    public void Posting_AssignsNumber_AndApproverCannotBeTheSeller_BR02()
    {
        var invoice = Create(Customer(), PaymentType.Cash, PricingEngine.Price(Rice, 1, 8, []));

        invoice.Post("INV-HQ-2026-000001", Today, Now, new Actor(Rep.RepId, "أحمد")).Error.Code.ShouldBe("BR-02.SelfApproval");
        invoice.Post("INV-HQ-2026-000001", Today, Now, new Actor(Guid.NewGuid(), "المشرف")).IsSuccess.ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Posted);
        invoice.Cancel(Rep.RepId).Error.Code.ShouldBe("BR-07.PostedImmutable");
    }

    [Fact]
    public void Receipt_AllocationMustEqualAmount_BR08()
    {
        var customer = Customer();
        var a = Create(customer, PaymentType.Credit, PricingEngine.Price(Rice, 1, 0, []));
        var b = Create(customer, PaymentType.Credit, PricingEngine.Price(Rice, 2, 0, []));
        a.Post("INV-1", Today.AddDays(-40), Now).IsSuccess.ShouldBeTrue();
        b.Post("INV-2", Today, Now).IsSuccess.ShouldBeTrue();

        Receipt.Create("RCP-1", customer, Rep, 30_000, PaymentMethod.Cash, null, [(a, 20_000), (b, 5_000)], Today, Now, null, null)
            .Error.Code.ShouldBe("BR-08.AllocationMismatch");

        // التوزيع التلقائي يسدد الأقدم استحقاقاً أولاً
        var auto = Receipt.AutoAllocate([b, a], 30_000);
        auto[0].Invoice.ShouldBe(a);
        auto[0].Amount.ShouldBe(20_000);
        auto[1].Amount.ShouldBe(10_000);

        var receipt = Receipt.Create("RCP-1", customer, Rep, 30_000, PaymentMethod.Cash, null, auto, Today, Now, null, null);
        receipt.IsSuccess.ShouldBeTrue();
        a.Balance.ShouldBe(0);
        b.Balance.ShouldBe(30_000);
    }

    [Fact]
    public void Return_LimitedToRemaining_AndExcessBecomesCreditNote()
    {
        var invoice = Create(Customer(), PaymentType.Cash, PricingEngine.Price(Rice, 4, 0, []));
        invoice.Post("INV-1", Today, Now).IsSuccess.ShouldBeTrue();
        Receipt.Create("RCP-1", Customer() with { Id = invoice.CustomerId }, Rep, 80_000, PaymentMethod.Cash, null, [(invoice, 80_000)], Today, Now, null, null)
            .IsSuccess.ShouldBeTrue();

        var tooMany = SalesReturn.Request(invoice, Rep, [new(Rice.ProductId, 5, ItemCondition.Sound)], "تالف", new Dictionary<Guid, decimal>(), 30, Today, Now);
        tooMany.Error.Code.ShouldBe("Sales.ReturnExceedsSold");

        var ret = SalesReturn.Request(invoice, Rep, [new(Rice.ProductId, 1, ItemCondition.Damaged)], "تالف", new Dictionary<Guid, decimal>(), 30, Today, Now).Value;
        ret.Approve(new Actor(Rep.RepId, "أحمد"), "SRT-1", invoice, Now, null).Error.Code.ShouldBe("BR-02.SelfApproval");

        var excess = ret.Approve(new Actor(Guid.NewGuid(), "المشرف"), "SRT-1", invoice, Now, null);

        excess.Value.ShouldBe(20_000); // الفاتورة مسددة بالكامل، فالقيمة كلها إشعار دائن
        ret.CostAmount.ShouldBe(15_000); // BR-15: يُعكس بالتكلفة الأصلية
        invoice.Lines.Single().ReturnedQuantity.ShouldBe(1);
    }

    [Fact]
    public void Return_OutsideWindow_IsRejected()
    {
        var invoice = Create(Customer(), PaymentType.Cash, PricingEngine.Price(Rice, 1, 0, []));
        invoice.Post("INV-1", Today.AddDays(-45), Now).IsSuccess.ShouldBeTrue();

        SalesReturn.Request(invoice, Rep, [new(Rice.ProductId, 1, ItemCondition.Sound)], "x", new Dictionary<Guid, decimal>(), 30, Today, Now)
            .Error.Code.ShouldBe("Sales.ReturnWindowClosed");
    }
}
