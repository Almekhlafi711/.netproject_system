using Shouldly;
using SmartRep.Integration.Domain.Outbound;

namespace SmartRep.UnitTests.Integration;

/// <summary>دورة حياة المستند الصادر إلى نظام الشركة: القبول، والرفض، والفشل المؤقت وجدول إعادته، والإعادة اليدوية.</summary>
public sealed class OutboundDocumentTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    private static OutboundDocument NewDocument() =>
        OutboundDocument.Create(Guid.NewGuid(), "sales", "invoices", "Invoice", Guid.NewGuid(), "INV-HQ-2026-000001", "{}", new string('A', 64), Now);

    [Fact]
    public void New_IsPendingAndDueImmediately()
    {
        var document = NewDocument();

        document.Status.ShouldBe(OutboundStatus.Pending);
        document.NextAttemptAtUtc.ShouldBe(Now);
        document.Attempts.ShouldBe(0);
    }

    [Fact]
    public void Accepted_KeepsTheCompanyReference()
    {
        var document = NewDocument();
        document.MarkAccepted("JV-0001", Now);

        document.Status.ShouldBe(OutboundStatus.Accepted);
        document.ExternalReference.ShouldBe("JV-0001");
        document.AcceptedAtUtc.ShouldBe(Now);
        document.Attempts.ShouldBe(1);
    }

    [Fact]
    public void TransientFailures_BackOffIncreasingly_ThenStopForManualRetry()
    {
        var document = NewDocument();
        var at = Now;
        var previousDelay = TimeSpan.Zero;

        for (var attempt = 1; attempt < OutboundDocument.MaxAttempts; attempt++)
        {
            document.MarkAttemptFailed("انقطاع", at);
            document.Status.ShouldBe(OutboundStatus.Pending);

            var delay = document.NextAttemptAtUtc - at;
            delay.ShouldBeGreaterThanOrEqualTo(previousDelay);
            delay.ShouldBeLessThanOrEqualTo(TimeSpan.FromHours(6));
            previousDelay = delay;
            at = document.NextAttemptAtUtc;
        }

        document.MarkAttemptFailed("انقطاع", at);
        document.Status.ShouldBe(OutboundStatus.Failed);
        document.Attempts.ShouldBe(OutboundDocument.MaxAttempts);
    }

    [Fact]
    public void Rejected_StopsAtOnce_AndManualRetryStartsAFreshCycle()
    {
        var document = NewDocument();
        document.MarkRejected("العميل غير موجود في نظام الشركة", Now);
        document.Status.ShouldBe(OutboundStatus.Rejected);

        var later = Now.AddHours(1);
        document.Retry(later).IsSuccess.ShouldBeTrue();

        document.Status.ShouldBe(OutboundStatus.Pending);
        document.Attempts.ShouldBe(0);
        document.NextAttemptAtUtc.ShouldBe(later);
    }

    [Fact]
    public void Retry_IsRefused_ForPendingOrAcceptedDocuments()
    {
        var pending = NewDocument();
        pending.Retry(Now).IsFailure.ShouldBeTrue();

        var accepted = NewDocument();
        accepted.MarkAccepted("JV-1", Now);
        accepted.Retry(Now).IsFailure.ShouldBeTrue();
        accepted.Status.ShouldBe(OutboundStatus.Accepted);
    }
}
