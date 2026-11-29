using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Integration.Domain;
using SmartRep.Integration.Domain.Outbound;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.Integration.Application.Abstractions;

/// <summary>جداول وحدة التكامل.</summary>
public interface IIntegrationDbContext : IUnitOfWork
{
    /// <summary>دفعات التصدير الليلي (الأسلوب السابق، يبقى حتى تنتقل المبيعات إلى الإرسال الكامل).</summary>
    DbSet<ErpExportBatch> Batches { get; }

    DbSet<ApiClient> ApiClients { get; }

    /// <summary>حالة كل مسار مزامنة لكل شركة.</summary>
    DbSet<SyncState> SyncStates { get; }

    /// <summary>سجل تشغيلات المزامنة.</summary>
    DbSet<SyncRun> SyncRuns { get; }

    /// <summary>السجلات الواردة التي رُفض تطبيقها.</summary>
    DbSet<SyncRecordError> SyncRecordErrors { get; }

    /// <summary>طابور المستندات الصادرة إلى أنظمة الشركة.</summary>
    DbSet<OutboundDocument> OutboundDocuments { get; }
}
