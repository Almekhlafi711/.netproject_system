using Hangfire;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Profitability.Application.Abstractions;
using SmartRep.Profitability.Application.Costs;
using SmartRep.Profitability.Application.Engine;
using SmartRep.Profitability.Infrastructure.Persistence;
using SmartRep.Profitability.Presentation;

namespace SmartRep.Profitability.Infrastructure;

/// <summary>
/// تسجيل وحدة الربحية (FR-23..FR-25، FR-30): معاملات التكلفة بنسخها، ومحرك التكلفة اللحظي الذي يستمع لأحداث
/// الترحيل وإقفال الرحلات، وسلسلة صافي الربح وتحليله حسب الأبعاد، وإنذار الخسارة الفوري.
/// </summary>
public sealed class ProfitabilityModule : IModule
{
    public string Name => ProfitabilityDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ProfitabilityDbContext>(configuration, ProfitabilityDbContext.SchemaName);
        services.AddScoped<IProfitabilityDbContext>(sp => sp.GetRequiredService<ProfitabilityDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        services.AddScoped<ParameterResolver>();
        services.AddScoped<ProfitPoster>();
        services.AddScoped<ChannelPoster>();
        services.AddScoped<ProfitAlertNotifier>();
        services.AddScoped<ProfitBackfill>();
        services.AddScoped<ProfitDayCloser>();
        services.AddScoped<CreditAgingJob>();
        services.AddScoped<SmartRep.Application.Abstractions.Directory.IProfitPreview, ProfitPreviewService>();
        services.AddScoped<ProfitabilitySeeder>();
        services.AddScoped<Application.Forecasting.ForecastRunner>();
        services.AddScoped<SmartRep.Application.Abstractions.Approvals.IApprovalEffect, Application.Forecasting.RecommendationApprovalEffect>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => ProfitabilityEndpoints.Map(app);

    public void ConfigureJobs(IRecurringJobManager jobs)
    {
        // بعد منتصف الليل بتوقيت اليمن: الأيام المنقضية بلا رحلة تُقفل بتكلفة يومها، فلا يبقى تقدير لحظي في التقارير
        jobs.AddOrUpdate<ProfitDayCloser>("profit-day-close", closer => closer.CloseOpenDaysAsync(CancellationToken.None), "30 21 * * *");

        // UC-34: التحليل الدوري بعد إقفال الأيام، فيبني التنبؤ على تكاليف فعلية لا تقديرية
        jobs.AddOrUpdate<CreditAgingJob>("profit-credit-aging", job => job.RunAsync(CancellationToken.None), "0 22 * * *");
        jobs.AddOrUpdate<Application.Forecasting.ForecastRunner>("profit-forecast", runner => runner.RunAllAsync(CancellationToken.None), "15 22 * * *");
    }
}
