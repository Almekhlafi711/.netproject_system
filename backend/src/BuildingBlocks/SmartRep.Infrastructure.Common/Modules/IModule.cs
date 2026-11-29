using Hangfire;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartRep.Infrastructure.Common.Modules;

/// <summary>
/// عقد كل وحدة في النظام (Module). الـ Host لا يعرف تفاصيل أي وحدة،
/// بل يستدعي هاتين الدالتين فقط، فإضافة وحدة جديدة = سطر واحد في قائمة الوحدات.
/// </summary>
public interface IModule
{
    /// <summary>اسم الوحدة، ويُستخدم أيضاً اسماً لـ schema قاعدة البيانات وبادئةً لمساراتها.</summary>
    string Name { get; }

    /// <summary>تسجيل خدمات الوحدة: DbContext، المعالجات، المستودعات، المهام الخلفية.</summary>
    void Register(IServiceCollection services, IConfiguration configuration);

    /// <summary>تعريف نقاط الـ API الخاصة بالوحدة تحت <c>/api/v1/{Name}</c>.</summary>
    void MapEndpoints(IEndpointRouteBuilder app);

    /// <summary>
    /// تسجيل المهام المجدولة للوحدة في Hangfire (مثل التنظيف اليومي أو التصعيد الآلي).
    /// اختيارية: التنفيذ الافتراضي لا يسجّل شيئاً.
    /// </summary>
    void ConfigureJobs(IRecurringJobManager jobs)
    {
    }

    /// <summary>تعريف مراكز الاتصال اللحظي (SignalR) على الجذر خارج مسارات /api. اختيارية.</summary>
    void MapHubs(IEndpointRouteBuilder app)
    {
    }
}
