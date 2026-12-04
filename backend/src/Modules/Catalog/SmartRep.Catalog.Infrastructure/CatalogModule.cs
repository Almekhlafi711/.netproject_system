using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Catalog.Application.Abstractions;
using SmartRep.Catalog.Application.Sync;
using SmartRep.Catalog.Infrastructure.Persistence;
using SmartRep.Catalog.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Catalog.Infrastructure;

/// <summary>تسجيل وحدة المنتجات وقوائم الأسعار وقواعد الخصم (FR-04).</summary>
public sealed class CatalogModule : IModule
{
    public string Name => CatalogDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(configuration, CatalogDbContext.SchemaName);
        services.AddScoped<ICatalogDbContext>(sp => sp.GetRequiredService<CatalogDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        // نسخ الـ ERP (ADR-0009): الفئات والأصناف من مجال المخزون، وقوائم الأسعار من مجال المبيعات
        services.AddScoped<IReplicaApplier<ProductCategoryRecord>, ProductCategoryReplica>();
        services.AddScoped<IReplicaApplier<ProductRecord>, ProductReplica>();
        services.AddScoped<IReplicaApplier<PriceListRecord>, PriceListReplica>();

        // عقد للوحدات الأخرى: العملاء يتحققون من قائمة أسعارهم عبره
        services.AddScoped<ICatalogDirectory, CatalogDirectory>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => CatalogEndpoints.Map(app);
}
