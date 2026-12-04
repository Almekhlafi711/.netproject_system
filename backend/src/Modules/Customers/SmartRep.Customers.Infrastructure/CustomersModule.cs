using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Customers.Application.Abstractions;
using SmartRep.Customers.Application.Shared;
using SmartRep.Customers.Application.Sync;
using SmartRep.Customers.Infrastructure.Persistence;
using SmartRep.Customers.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Customers.Infrastructure;

/// <summary>تسجيل وحدة العملاء: العملاء، المستهدفون، الإسناد والتحويل، الموزعون والوكلاء (FR-02، 03، 05، 07).</summary>
public sealed class CustomersModule : IModule
{
    public string Name => CustomersDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CustomersDbContext>(configuration, CustomersDbContext.SchemaName);
        services.AddScoped<ICustomersDbContext>(sp => sp.GetRequiredService<CustomersDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddScoped<ICodeGenerator, SqlCodeGenerator>();
        services.AddScoped<Placement>();
        services.AddScoped<RepLookup>();
        services.AddScoped<CustomersSeeder>();

        // نسخة العملاء من مجال العملاء في الـ ERP (ADR-0009، F3.6)
        services.AddScoped<IReplicaApplier<CustomerRecord>, CustomerReplica>();

        // عقد للوحدات الأخرى (التخطيط، الميدان، المبيعات) بدل قراءة جداول crm مباشرة
        services.AddScoped<ICustomerDirectory, CustomerDirectory>();
        services.AddScoped<ICommercialControl, CommercialControl>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => CustomersEndpoints.Map(app);
}
