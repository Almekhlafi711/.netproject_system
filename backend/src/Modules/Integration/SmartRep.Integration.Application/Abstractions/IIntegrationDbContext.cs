using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Data;
using SmartRep.Integration.Domain;

namespace SmartRep.Integration.Application.Abstractions;

/// <summary>جداول وحدة التكامل.</summary>
public interface IIntegrationDbContext : IUnitOfWork
{
    DbSet<ErpExportBatch> Batches { get; }

    DbSet<ApiClient> ApiClients { get; }
}
