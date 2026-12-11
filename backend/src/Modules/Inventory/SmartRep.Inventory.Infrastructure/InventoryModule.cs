using Hangfire;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
using SmartRep.Inventory.Application.Variances;
using SmartRep.Inventory.Infrastructure.Persistence;
using SmartRep.Inventory.Presentation;

namespace SmartRep.Inventory.Infrastructure;

/// <summary>تسجيل وحدة المخزون المتحرك: المواقع، الحركات والأرصدة، الطلب والتحميل، التحويل والاستلام، الجرد (FR-13).</summary>
public sealed class InventoryModule : IModule
{
    public string Name => InventoryDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext>(configuration, InventoryDbContext.SchemaName);
        services.AddScoped<IInventoryDbContext>(sp => sp.GetRequiredService<InventoryDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddScoped<IDocumentNumbers, SqlDocumentNumbers>();
        services.AddScoped<InventoryAccess>();
        services.AddScoped<StockPoster>();
        services.AddScoped<IStockWrites, StockWrites>();
        services.AddScoped<ProductResolver>();
        services.AddScoped<InventorySeeder>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IVanStock, VanStock>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IInventoryDirectory, InventoryDirectory>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IWarehouseStock, WarehouseStock>();

        // فروق الاستلام (F5.5): التقييم والتسوية والسماع والاعتماد المستقل
        services.AddScoped<IToleranceLock, ToleranceLock>();
        services.AddScoped<TolerancePolicyReader>();
        services.AddScoped<VarianceSettlement>();
        services.AddScoped<VarianceNotices>();
        services.AddScoped<VarianceExecution>();
        services.AddScoped<VarianceStatementExpiry>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, TransferVarianceApprovalEffect>();
    }

    public void ConfigureJobs(IRecurringJobManager jobs)
    {
        // انقضاء مهلة الإفادة: «لم يرد» ثم الاعتماد، دون اعتباره موافقة (القرار 2)
        jobs.AddOrUpdate<VarianceStatementExpiry>(
            "inventory:variance-statement-expiry",
            s => s.RunAsync(CancellationToken.None),
            "*/15 * * * *");
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => InventoryEndpoints.Map(app);
}
