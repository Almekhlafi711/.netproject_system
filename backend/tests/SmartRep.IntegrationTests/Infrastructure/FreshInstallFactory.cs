using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SmartRep.IntegrationTests.Infrastructure;

/// <summary>
/// تثبيت جديد: الخادم على قاعدة خاصة به كما يبدأ في الإنتاج، بلا بيانات عرض (الشركة وحدها من الزرع، والمسؤول)،
/// ومجال المحاسبة إما المحاكي أو نظام متعطل. يُبنى أكثر من مرة على القاعدة نفسها ليُختبر ما يحدث عند كل بدء.
/// </summary>
public sealed class FreshInstallFactory(string connectionString, CompanySimulatorFactory? accounting) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        SmartRepApiFactory.UseTestSettings(builder, connectionString);
        SmartRepApiFactory.UseAccountingSimulator(builder, accounting);
    }
}
