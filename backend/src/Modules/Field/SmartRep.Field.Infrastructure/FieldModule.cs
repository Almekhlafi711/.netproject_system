using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Field.Application.Abstractions;
using SmartRep.Field.Application.Shared;
using SmartRep.Field.Infrastructure.Persistence;
using SmartRep.Field.Infrastructure.Realtime;
using SmartRep.Field.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Field.Infrastructure;

/// <summary>
/// تسجيل وحدة الميدان: الرحلة اليومية، تتبع GPS، الزيارات والتحقق الجغرافي، التنبيهات، وخريطة الفريق اللحظية (FR-17..22).
/// </summary>
public sealed class FieldModule : IModule
{
    public string Name => FieldDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FieldDbContext>(configuration, FieldDbContext.SchemaName);
        services.AddScoped<IFieldDbContext>(sp => sp.GetRequiredService<FieldDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddSignalR();
        services.AddScoped<IFieldRealtime, SignalRFieldRealtime>();
        services.AddScoped<FieldAccess>();
        services.AddScoped<TrackingMonitor>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IFieldDirectory, FieldDirectory>();

        // مالية الميدان: المصروفات والإغلاق اليومي والعهد، وآثار قرارات الاعتماد عليها
        services.AddScoped<IFieldNumbers, SqlFieldNumbers>();
        services.AddScoped<Application.Finance.FieldFiles>();
        services.AddScoped<Application.Finance.ClosingService>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Finance.ExpenseApprovalEffect>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Finance.ClosingApprovalEffect>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Finance.CustodyApprovalEffect>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        FieldEndpoints.Map(app);
        FieldFinanceEndpoints.Map(app);
    }

    public void MapHubs(IEndpointRouteBuilder app) => app.MapHub<TrackingHub>("/hubs/tracking");
}
