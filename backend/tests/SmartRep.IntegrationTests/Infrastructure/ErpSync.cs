using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>تشغيل مسار مزامنة من المحاكي فوراً في الاختبار (بدل انتظار جدوله)، كما يشغّله مسؤول التقنية عند الطلب.</summary>
public static class ErpSync
{
    public static async Task<Guid> CompanyIdAsync(SmartRepApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
    }

    public static async Task<SyncRun?> RunAsync(SmartRepApiFactory factory, string feed, CancellationToken ct)
    {
        var companyId = await CompanyIdAsync(factory, ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<SyncOrchestrator>();
        return await orchestrator.RunAsync(companyId, orchestrator.Find(feed)!, "اختبار", ct);
    }

    public static async Task Eventually(Func<Task<bool>> condition, CancellationToken ct)
    {
        for (var i = 0; i < 60; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, ct);
        }

        throw new TimeoutException("لم يتحقق الشرط خلال 30 ثانية.");
    }
}
