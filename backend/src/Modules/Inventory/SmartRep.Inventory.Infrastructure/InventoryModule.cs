using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Application.Abstractions;
using SmartRep.Inventory.Application.Shared;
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
        services.AddScoped<ProductResolver>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, SmartRep.Inventory.Application.TransferVarianceApprovalEffect>();
        services.AddScoped<InventorySeeder>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IVanStock, VanStock>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IInventoryDirectory, InventoryDirectory>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IWarehouseStock, WarehouseStock>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => InventoryEndpoints.Map(app);
}
