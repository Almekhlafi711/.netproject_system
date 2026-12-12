using Hangfire;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.Governance.Infrastructure.Services;
using SmartRep.Governance.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Web;

namespace SmartRep.Governance.Infrastructure;

/// <summary>تسجيل وحدة الحوكمة: سجل التدقيق، السياسات، الترقيم، عدم التكرار.</summary>
public sealed class GovernanceModule : IModule
{
    public string Name => GovernanceDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<GovernanceDbContext>(configuration, GovernanceDbContext.SchemaName);
        services.AddScoped<IGovernanceDbContext>(sp => sp.GetRequiredService<GovernanceDbContext>());

        services.AddHybridCache();
        services.AddSingleton<PolicyProvider>();
        services.AddSingleton<IPolicyProvider>(sp => sp.GetRequiredService<PolicyProvider>());
        services.AddSingleton<IPolicyCacheInvalidator>(sp => sp.GetRequiredService<PolicyProvider>());

        services.AddScoped<IdempotencyStore>();
        services.AddScoped<IdempotencyScope>();
        services.AddScoped<IIdempotencyStore>(sp => sp.GetRequiredService<IdempotencyStore>());

        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);
        services.AddScoped<GovernanceSeeder>();

        // محرك الاعتماد والتصعيد (FR-38): المستندات تطلب اعتمادها بحدث في معاملتها (F2.2b)، والوحدات تسجل آثارها (IApprovalEffect)
        services.AddScoped<Application.Approvals.ApprovalService>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalService>(sp => sp.GetRequiredService<Application.Approvals.ApprovalService>());
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        GovernanceEndpoints.Map(app);
        ArchiveEndpoints.Map(app);
        ApprovalEndpoints.Map(app);
    }

    public void ConfigureJobs(IRecurringJobManager jobs)
    {
        // تنظيف مفاتيح عدم التكرار المنتهية يومياً الساعة 3 فجراً (وقت خمول العمل الميداني)
        jobs.AddOrUpdate<IdempotencyStore>(
            "gov-idempotency-purge",
            store => store.PurgeExpiredAsync(CancellationToken.None),
            "0 3 * * *");

        // التصعيد الآلي لطلبات الاعتماد المتأخرة (UC-21): كل 5 دقائق
        jobs.AddOrUpdate<Application.Approvals.ApprovalService>(
            "gov-approvals-escalation",
            service => service.EscalateOverdueAsync(CancellationToken.None),
            "*/5 * * * *");
    }
}
