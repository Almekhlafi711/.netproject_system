using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Distribution.Application.Abstractions;
using SmartRep.Distribution.Infrastructure.Persistence;
using SmartRep.Distribution.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Distribution.Infrastructure;

/// <summary>
/// تسجيل وحدة قناة الموزعين والوكلاء (FR-15، UC-32): طلبياتهم من المستودع، وتحصيلاتهم، ومرتجعاتهم، وشحناتهم،
/// وحملاتهم الترويجية؛ وكلها أحداث يحمّلها محرك الربحية على مركز ربحية كل شريك (FR-26).
/// </summary>
public sealed class DistributionModule : IModule
{
    public string Name => DistributionDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<DistributionDbContext>(configuration, DistributionDbContext.SchemaName);
        services.AddScoped<IDistributionDbContext>(sp => sp.GetRequiredService<DistributionDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddScoped<IDistributionUnitOfWork, DistributionUnitOfWork>();
        services.AddScoped<DistributionClock>();
        services.AddScoped<DistributionAccess>();
        services.AddScoped<PartnerProfiles>();
        services.AddScoped<DistributionSeeder>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IDistributionDirectory, DistributionDirectory>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Operations.PartnerOrderApprovalEffect>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => DistributionEndpoints.Map(app);
}
