extern alias simulator;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using simulator::SmartRep.CompanySimulator.Systems.Accounting;
using simulator::SmartRep.CompanySimulator.Systems.Sales;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// محاكي نظام الـ ERP نفسه (ADR-0007) داخل عملية الاختبار: الخادم يتصل به بمحوّل HTTP الحقيقي، فتصل البيانات الأساسية
/// إلى قاعدة الاختبار بالطريق نفسه الذي تصل به في الإنتاج. والاختبار يغيّر بياناته (كإيقاف فرع) عبر <see cref="Accounting"/>.
/// </summary>
public sealed class CompanySimulatorFactory : WebApplicationFactory<AccountingStore>
{
    public const string ApiKey = "simulator-test-key";

    /// <summary>العنوان الذي يُضبط للخادم؛ الطلبات لا تخرج من العملية (معالج HTTP في الذاكرة).</summary>
    public static string BaseUrl(string system) => $"http://simulator/{system}/v1/";

    /// <summary>بيانات مجال المحاسبة في المحاكي.</summary>
    public AccountingStore Accounting => Services.GetRequiredService<AccountingStore>();

    /// <summary>بيانات مجال المبيعات في المحاكي (المناديب).</summary>
    public SalesStore Sales => Services.GetRequiredService<SalesStore>();

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("ApiKey", ApiKey);
}
