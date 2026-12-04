using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Integration.Application.Sync;
using SmartRep.Integration.Domain.Sync;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// ما تحتاجه اختبارات النسخ: تشغيل مسار مزامنة الآن كما يشغّله المجدول، وتعديل المحاكي كما يفعل موظف الشركة في الـ ERP
/// (مسارات <c>/simulator</c> نفسها التي يستخدمها العرض)، وكتابة صف محلي قديم مباشرة في القاعدة.
/// </summary>
public static class ErpSync
{
    public static async Task<Guid> CompanyIdAsync(this SmartRepApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IOrganizationDirectory>().GetCompanyIdsAsync(ct))[0];
    }

    /// <summary>يشغّل المسار للشركة ويعيد تشغيله، أو يفشل إن لم يكن المسار مجدولاً.</summary>
    public static async Task<SyncRun> SyncAsync(this SmartRepApiFactory factory, string feedName, CancellationToken ct)
    {
        var companyId = await factory.CompanyIdAsync(ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<SyncOrchestrator>();
        var feed = orchestrator.Find(feedName).ShouldNotBeNull($"المسار {feedName} غير مجدول");
        var run = (await orchestrator.RunAsync(companyId, feed, "اختبار", ct)).ShouldNotBeNull($"النظام المصدر لـ {feedName} غير مضبوط");
        run.Error.ShouldBeNull();
        return run;
    }

    /// <summary>تعديل في المحاكي (أو إضافة) كما يفعله موظف الشركة: <c>PUT /simulator/{path}</c>.</summary>
    public static async Task ErpChangeAsync(this SmartRepApiFactory factory, string path, object change, CancellationToken ct)
    {
        using var client = factory.Simulator.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", CompanySimulatorFactory.ApiKey);
        (await client.PutAsJsonAsync($"/simulator/{path}", change, ct)).EnsureSuccessStatusCode();
    }

    public static async Task ExecuteSqlAsync(string sql, CancellationToken ct)
    {
        await using var connection = new SqlConnection(SmartRepApiFactory.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>ينتظر شرطاً يتحقق في الخلفية (الـ Outbox مثلاً) حتى 30 ثانية.</summary>
    public static async Task EventuallyAsync(Func<Task<bool>> condition, CancellationToken ct)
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
