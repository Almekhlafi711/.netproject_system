using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Planning.Application.Abstractions;
using SmartRep.Planning.Application.Shared;
using SmartRep.Planning.Infrastructure.Persistence;
using SmartRep.Planning.Presentation;

namespace SmartRep.Planning.Infrastructure;

/// <summary>تسجيل وحدة التخطيط: خطط السير (FR-06) والأهداف بالقيمة والكمية ومزيج المنتجات (FR-08).</summary>
public sealed class PlanningModule : IModule
{
    public string Name => PlanningDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlanningDbContext>(configuration, PlanningDbContext.SchemaName);
        services.AddScoped<IPlanningDbContext>(sp => sp.GetRequiredService<PlanningDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);
        services.AddScoped<PlanningAccess>();
        services.AddScoped<PlanningSeeder>();

        // عقد لوحدة الميدان: الخطة المنشورة لليوم
        services.AddScoped<IPlanDirectory, PlanDirectory>();
        services.AddScoped<IPlanningActions, PlanningActions>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => PlanningEndpoints.Map(app);
}
