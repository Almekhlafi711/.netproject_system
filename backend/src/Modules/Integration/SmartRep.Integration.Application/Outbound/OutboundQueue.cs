using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.SharedKernel.Integration;

namespace SmartRep.Integration.Application.Outbound;

/// <summary>
/// طابور الإرسال (<see cref="IOutboundQueue"/>): يحفظ المستند بحمولته وبصمتها مرة واحدة. الحدث الذي يطلب الإرسال قد
/// يُعاد (الـ Outbox يضمن التسليم مرة على الأقل)، فالإضافة الثانية للمستند نفسه لا تفعل شيئاً، ويحميها أيضاً فهرس فريد
/// في القاعدة إن تزامنت إضافتان.
/// </summary>
public sealed class OutboundQueue(IIntegrationDbContext db, TimeProvider time) : IOutboundQueue
{
    /// <summary>صيغة العقد: أسماء الحقول camelCase كما في كل واجهات الويب.</summary>
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync(OutboundRequest request, CancellationToken cancellationToken)
    {
        if (!SourceSystems.IsKnown(request.TargetSystem))
        {
            throw new ArgumentException($"نظام غير معروف: {request.TargetSystem}", nameof(request));
        }

        if (await ExistsAsync(request, cancellationToken))
        {
            return;
        }

        var payload = JsonSerializer.Serialize(request.Payload, request.Payload.GetType(), Json);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        var document = OutboundDocument.Create(
            request.CompanyId, request.TargetSystem, request.Path, request.DocumentType, request.DocumentId, request.DocumentNumber,
            payload, hash, time.GetUtcNow().UtcDateTime);
        db.OutboundDocuments.Add(document);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.OutboundDocuments.Entry(document).State = EntityState.Detached;

            // إضافة متزامنة سبقتنا للمستند نفسه: الفهرس الفريد منع التكرار، والنتيجة المطلوبة متحققة. غير ذلك خطأ حقيقي
            if (!await ExistsAsync(request, cancellationToken))
            {
                throw;
            }
        }
    }

    private Task<bool> ExistsAsync(OutboundRequest request, CancellationToken cancellationToken) =>
        db.OutboundDocuments.AnyAsync(
            d => d.TargetSystem == request.TargetSystem && d.DocumentType == request.DocumentType && d.DocumentId == request.DocumentId,
            cancellationToken);
}
