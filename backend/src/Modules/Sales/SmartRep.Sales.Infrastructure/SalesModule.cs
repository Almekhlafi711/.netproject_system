using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Sales.Application.Abstractions;
using SmartRep.Sales.Application.Shared;
using SmartRep.Sales.Infrastructure.Persistence;
using SmartRep.Sales.Presentation;

namespace SmartRep.Sales.Infrastructure;

/// <summary>
/// تسجيل وحدة المبيعات: البيع الميداني والفواتير، التحقق الائتماني والاعتماد، التحصيل والذمم وأعمارها،
/// المرتجعات والإشعارات الدائنة (FR-09..FR-12).
/// </summary>
public sealed class SalesModule : IModule
{
    public string Name => SalesDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SalesDbContext>(configuration, SalesDbContext.SchemaName);
        services.AddScoped<ISalesDbContext>(sp => sp.GetRequiredService<SalesDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddScoped<ISalesUnitOfWork, SalesUnitOfWork>();
        services.AddScoped<SalesClock>();
        services.AddScoped<SalesAccess>();
        services.AddScoped<CustomerProfiles>();
        services.AddScoped<InvoicePricer>();
        services.AddScoped<CreditPositions>();
        services.AddScoped<SmartRep.Application.Abstractions.Integration.IReplicaApplier<SmartRep.Application.Abstractions.Integration.Contracts.ReceivableRecord>, Application.Sync.ReceivableReplica>();
        services.AddScoped<SalesSeeder>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.ISalesDirectory, SalesDirectory>();

        // آثار قرارات الاعتماد على مستندات المبيعات (يستدعيها محرك الاعتماد عند القرار النهائي)
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Invoices.InvoiceApprovalEffect>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Returns.ReturnApprovalEffect>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => SalesEndpoints.Map(app);
}
