using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Domain.Outbound;

namespace SmartRep.Integration.Application.Outbound;

/// <summary>
/// مرسِل المستندات الصادرة: يأخذ ما حان موعده من الطابور ويرسله بمفتاح منع التكرار، ويحفظ النتيجة بعد كل مستند فلا
/// يضيع تقدّم إن توقف في منتصف الدفعة. يعمل كل دقيقة، ولا يعمل منه إلا نسخة واحدة في الوقت نفسه.
/// العمل الميداني لا ينتظره أبداً: المستند محفوظ عندنا، والإرسال شأن منفصل.
/// </summary>
public sealed partial class OutboundDispatcher(IIntegrationDbContext db, ICompanySystemsClient client, TimeProvider time, ILogger<OutboundDispatcher> logger)
{
    public const int BatchSize = 50;

    /// <summary>يرسل دفعة مما حان موعده، ويعيد عدد المقبول منها.</summary>
    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var due = await db.OutboundDocuments
            .Where(d => d.Status == OutboundStatus.Pending && d.NextAttemptAtUtc <= now)
            .OrderBy(d => d.NextAttemptAtUtc)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        var accepted = 0;
        foreach (var document in due)
        {
            // نظام غير مضبوط: يبقى المستند في الطابور دون احتساب محاولة، ويُرسل حين يُضبط الاتصال
            if (!client.IsConfigured(document.TargetSystem))
            {
                continue;
            }

            var outcome = await client.SendAsync(document.TargetSystem, document.Path, document.DocumentId, document.PayloadJson, cancellationToken);
            var at = time.GetUtcNow().UtcDateTime;
            switch (outcome.Kind)
            {
                case SendOutcomeKind.Accepted:
                    document.MarkAccepted(outcome.ExternalReference ?? string.Empty, at);
                    accepted++;
                    break;
                case SendOutcomeKind.Rejected:
                    document.MarkRejected(outcome.Error ?? "رفضه نظام الشركة دون سبب", at);
                    LogRejected(logger, document.DocumentType, document.DocumentNumber, document.TargetSystem, outcome.Error);
                    break;
                default:
                    document.MarkAttemptFailed(outcome.Error ?? "فشل مؤقت في الإرسال", at);
                    break;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // مرسِل آخر (خادم ثانٍ أو تشغيل يدوي) عالج المستند نفسه وحفظ قبلنا: نتيجته هي المعتمدة، وإرسالنا المكرر
                // لم يُرحِّل مرتين بفضل مفتاح منع التكرار. نتجاوزه ونكمل البقية
                db.OutboundDocuments.Entry(document).State = EntityState.Detached;
                if (outcome.Kind == SendOutcomeKind.Accepted)
                {
                    accepted--;
                }
            }
        }

        return accepted;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{DocumentType} {DocumentNumber} rejected by {System}: {Reason}")]
    private static partial void LogRejected(ILogger logger, string documentType, string documentNumber, string system, string? reason);
}
