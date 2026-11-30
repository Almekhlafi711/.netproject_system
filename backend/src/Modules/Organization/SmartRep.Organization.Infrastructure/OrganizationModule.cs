using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Organization.Application.Sync;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Organization.Application.Abstractions;
using SmartRep.Organization.Infrastructure.Persistence;
using SmartRep.Organization.Presentation;

namespace SmartRep.Organization.Infrastructure;

/// <summary>
/// تسجيل وحدة الهيكل التنظيمي. هذا الكلاس هو كل ما يعرفه الـ Host عن الوحدة.
/// </summary>
public sealed class OrganizationModule : IModule
{
    public string Name => OrganizationDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationDbContext>(configuration, OrganizationDbContext.SchemaName);

        // طبقة التطبيق ترى الواجهة فقط، والتنفيذ هو نفس الـ DbContext المسجّل أعلاه
        services.AddScoped<IOrganizationDbContext>(sp => sp.GetRequiredService<OrganizationDbContext>());

        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);
        services.AddScoped<OrganizationSeeder>();

        // عقد للوحدات الأخرى (العملاء...) بدل قراءة جداول org مباشرة
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();

        // تطبيق المزامنة الواردة من مجال المحاسبة في الـ ERP (ADR-0007): ملف الشركة والفروع
        services.AddScoped<IReplicaApplier<CompanyRecord>, CompanyReplica>();
        services.AddScoped<IReplicaApplier<BranchRecord>, BranchReplica>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => OrganizationEndpoints.Map(app);
}
