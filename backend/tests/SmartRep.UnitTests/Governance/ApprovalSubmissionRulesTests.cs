using SmartRep.Field.Domain.Finance;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Pricing;
using SmartRep.SharedKernel.Contracts;

namespace SmartRep.UnitTests.Governance;

/// <summary>
/// F2.2b: المستند نفسه يطلب اعتماده ويسحب طلبه بحدث يُحفظ معه في معاملته. فلا يطلبه إلا مستند بانتظار الاعتماد، وبطلب
/// له هو ومن نوعه، وإلغاؤه يسحب الطلب معه.
/// </summary>
public sealed class ApprovalSubmissionRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly DateTime Now = new(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc);
    private static readonly SellerSnapshot Rep = new(Guid.NewGuid(), "أحمد", Guid.NewGuid());
    private static readonly PriceInfo Rice = new(Guid.NewGuid(), "FOD-001", "أرز", "مواد غذائية", "كيس", 20_000, 18_000, 0, 15_000);

    private static Invoice Invoice(decimal discount) => SmartRep.Sales.Domain.Invoices.Invoice.Create(
        new CustomerSnapshot(Guid.NewGuid(), "C-00001", "بقالة", Guid.NewGuid(), Guid.NewGuid(), null, 100_000, 30), Rep, PaymentType.Cash,
        [PricingEngine.Price(Rice, 1, discount, [])], (null, null), 0, 5, null, null, Today, null).Value;

    private static ApprovalRequestedEvent RequestFor(string type, Guid sourceId) => new(
        type, sourceId, "طلب", null, "خصم يدوي يتجاوز الصلاحية", 1_600, 18_000, Guid.NewGuid(), Guid.NewGuid(), null, Rep.RepId, Rep.RepName);

    [Fact]
    public void HeldInvoice_RequestsItsApproval_WithTheEventSavedAlongside()
    {
        var invoice = Invoice(discount: 8);
        var request = RequestFor(ApprovalTypes.SalesInvoice, invoice.Id);

        invoice.RequestApproval(request);

        invoice.DomainEvents.ShouldHaveSingleItem().ShouldBe(request);
    }

    [Fact]
    public void CancellingTheHeldInvoice_WithdrawsItsRequest()
    {
        var invoice = Invoice(discount: 8);

        invoice.Cancel(Rep.RepId).IsSuccess.ShouldBeTrue();

        var withdrawn = invoice.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<ApprovalWithdrawnEvent>();
        withdrawn.ShouldBe(new ApprovalWithdrawnEvent(ApprovalTypes.SalesInvoice, invoice.Id, Rep.RepId, Rep.RepName)
        {
            EventId = withdrawn.EventId,
            OccurredOnUtc = withdrawn.OccurredOnUtc,
        });
    }

    [Fact]
    public void FailedCancel_WithdrawsNothing()
    {
        var invoice = Invoice(discount: 8);

        invoice.Cancel(Guid.NewGuid()).IsFailure.ShouldBeTrue(); // ليس منشئها

        invoice.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void InvoiceWithinPolicy_HasNothingToRequest()
    {
        var invoice = Invoice(discount: 0);

        Should.Throw<InvalidOperationException>(() => invoice.RequestApproval(RequestFor(ApprovalTypes.SalesInvoice, invoice.Id)));
        invoice.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ApprovalTypes.SalesInvoice, false)] // نوع آخر
    [InlineData(ApprovalTypes.Custody, true)] // مستند آخر
    public void Document_RequestsOnlyItsOwnApproval(string type, bool otherDocument)
    {
        var custody = Custody.Request(
            "CUS-1", Guid.NewGuid(), Guid.NewGuid(), null, (Rep.RepId, Rep.RepName), CustodyKind.Cash, "سلفة", null, 50_000, (Rep.RepId, Rep.RepName), Now);

        Should.Throw<InvalidOperationException>(() => custody.RequestApproval(RequestFor(type, otherDocument ? Guid.NewGuid() : custody.Id)));
        custody.DomainEvents.ShouldBeEmpty();

        custody.RequestApproval(RequestFor(ApprovalTypes.Custody, custody.Id));
        custody.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<ApprovalRequestedEvent>().SourceId.ShouldBe(custody.Id);
    }
}
