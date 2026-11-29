using System.Text.Json;
using Shouldly;
using SmartRep.CompanySimulator.Contract;

namespace SmartRep.UnitTests.Integration;

/// <summary>
/// آليات عقد التكامل v1 كما ينفّذها المحاكي: الترقيم بالمؤشر لا يكرر سجلاً ولا يتخطاه (حتى مع تشارك الوقت)، والاستلام
/// بمفتاح منع التكرار يعيد المرجع نفسه. هذا هو السلوك الذي يجب أن يطابقه محوّل النظام الحقيقي.
/// </summary>
public sealed class CompanySimulatorContractTests
{
    private sealed record Item(string Id, DateTime ModifiedAtUtc);

    private static readonly DateTime T0 = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    // ثلاثة سجلات تتشارك الوقت نفسه: أصعب حالة للترقيم بالوقت وحده
    private static readonly Item[] Items =
    [
        new("E", T0.AddMinutes(2)), new("A", T0), new("C", T0.AddMinutes(1)), new("B", T0.AddMinutes(1)),
        new("D", T0.AddMinutes(1)), new("G", T0.AddMinutes(3)), new("F", T0.AddMinutes(3)),
    ];

    private static List<string> ReadAll(DateTime? since, int limit)
    {
        var ids = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = ChangeFeed.Page(Items, i => i.ModifiedAtUtc, i => i.Id, since, cursor, limit);
            ids.AddRange(page.Items.Select(i => i.Id));
            cursor = page.NextCursor;
            pages++;
            pages.ShouldBeLessThan(20);
        }
        while (cursor is not null);

        return ids;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(100)]
    public void Paging_ReturnsEveryRecordExactlyOnce_InModifiedThenIdOrder(int limit)
    {
        ReadAll(null, limit).ShouldBe(["A", "B", "C", "D", "E", "F", "G"]);
    }

    [Fact]
    public void ChangedSince_ReturnsOnlyLaterChanges()
    {
        ReadAll(T0.AddMinutes(1), 2).ShouldBe(["E", "F", "G"]);
    }

    [Fact]
    public void LastPage_HasNoCursor()
    {
        ChangeFeed.Page(Items, i => i.ModifiedAtUtc, i => i.Id, null, null, 7).NextCursor.ShouldBeNull();
        ChangeFeed.Page(Items, i => i.ModifiedAtUtc, i => i.Id, T0.AddDays(1), null, 7).Items.ShouldBeEmpty();
    }

    [Fact]
    public void Inbox_SameIdempotencyKey_ReturnsSameReference_WithoutSecondPosting()
    {
        var inbox = new Inbox();
        var payload = JsonDocument.Parse("""{"number":"INV-1"}""").RootElement;
        var key = Guid.NewGuid().ToString();

        var first = inbox.Receive("sales", "invoices", key, payload, "SI");
        var again = inbox.Receive("sales", "invoices", key, payload, "SI");
        var other = inbox.Receive("sales", "invoices", Guid.NewGuid().ToString(), payload, "SI");

        first.Duplicate.ShouldBeFalse();
        again.Duplicate.ShouldBeTrue();
        again.Reference.ShouldBe(first.Reference);
        other.Reference.ShouldNotBe(first.Reference);
        inbox.Documents.Count.ShouldBe(2);
    }
}
