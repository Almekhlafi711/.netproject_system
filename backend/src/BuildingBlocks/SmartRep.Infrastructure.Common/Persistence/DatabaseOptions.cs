using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartRep.Infrastructure.Common.Persistence;

/// <summary>
/// سلسلة اتصال القاعدة كإعداد يُتحقق منه عند بدء التشغيل (القرار T-3): في الحاوية تأتي من متغير البيئة
/// <c>ConnectionStrings__Database</c>، ونسيانها يجب أن يوقف التشغيل برسالة واضحة لا أن يظهر عند أول طلب.
/// </summary>
public sealed class DatabaseOptions
{
    public string? ConnectionString { get; set; }

    internal static void Register(IServiceCollection services, IConfiguration configuration) =>
        services.AddOptions<DatabaseOptions>()
            .Configure(o => o.ConnectionString = configuration.GetConnectionString(PersistenceExtensions.ConnectionStringName))
            .Validate(
                o => !string.IsNullOrWhiteSpace(o.ConnectionString),
                $"سلسلة الاتصال ConnectionStrings:{PersistenceExtensions.ConnectionStringName} غير مضبوطة "
                + "(user-secrets في التطوير، أو المتغير ConnectionStrings__Database في الحاوية).")
            .ValidateOnStart();
}
