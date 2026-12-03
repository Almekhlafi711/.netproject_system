using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SmartRep.Infrastructure.Common.Files;
using SmartRep.Integration.Infrastructure.CompanySystems;

namespace SmartRep.IntegrationTests;

/// <summary>
/// القرار T-3 (F0.2): الإعدادات تُفحص عند بدء التشغيل، قبل أي عمل على القاعدة. في الحاوية تأتي الإعدادات من متغيرات
/// البيئة، فالخطأ فيها يجب أن يوقف التشغيل برسالة تسمّي المفتاح لا أن يظهر عند أول طلب. لا تحتاج قاعدة بيانات.
/// </summary>
public sealed class ConfigurationValidationTests
{
    [Fact]
    public void Server_RefusesToStart_WithoutDatabaseConnection_AndNamesTheKey()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Database", "");
            builder.UseSetting("Jwt:SigningKey", "configuration-tests-signing-key-at-least-32-bytes");
            builder.UseSetting("Seed:MigrateOnStartup", "true");
        });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:Database", Messages(error));
    }

    [Fact]
    public void CompanySystems_UnconfiguredSystem_IsAllowed()
    {
        var options = Systems(("hr", new CompanySystemEndpoint()));

        Assert.True(new CompanySystemsOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void CompanySystems_ValidEndpoint_Passes()
    {
        var options = Systems(("accounting", Endpoint("https://erp.example.com/accounting/v1/", "key")));

        Assert.True(new CompanySystemsOptionsValidator().Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData("acounting", "https://erp.example.com/accounting/v1/", "key", "نظام غير معروف")]
    [InlineData("accounting", "ftp://erp.example.com/accounting/v1/", "key", "http أو https")]
    [InlineData("accounting", "https://erp.example.com/accounting/v1", "key", "شرطة مائلة")]
    [InlineData("accounting", "https://erp.example.com/accounting/v1/", "", "ApiKey")]
    public void CompanySystems_InvalidEndpoint_FailsWithTheKeyAndReason(string system, string url, string apiKey, string reason)
    {
        var result = new CompanySystemsOptionsValidator().Validate(null, Systems((system, Endpoint(url, apiKey))));

        Assert.True(result.Failed);
        Assert.Contains($"CompanySystems:{system}", result.FailureMessage);
        Assert.Contains(reason, result.FailureMessage);
    }

    [Theory]
    [InlineData("", 1024, "RootPath")]
    [InlineData("App_Data/files", 0, "MaxFileBytes")]
    [InlineData("App_Data/files", FileStorageOptionsValidator.MaxAllowedFileBytes + 1, "MaxFileBytes")]
    public void FileStorage_InvalidSettings_Fail(string rootPath, long maxBytes, string key)
    {
        var result = new FileStorageOptionsValidator().Validate(null, new FileStorageOptions { RootPath = rootPath, MaxFileBytes = maxBytes });

        Assert.True(result.Failed);
        Assert.Contains(key, result.FailureMessage);
    }

    [Fact]
    public void FileStorage_Defaults_Pass() =>
        Assert.True(new FileStorageOptionsValidator().Validate(null, new FileStorageOptions()).Succeeded);

    private static CompanySystemsOptions Systems(params (string System, CompanySystemEndpoint Endpoint)[] systems)
    {
        var options = new CompanySystemsOptions();
        foreach (var (system, endpoint) in systems)
        {
            options.Systems[system] = endpoint;
        }

        return options;
    }

    private static CompanySystemEndpoint Endpoint(string url, string apiKey) => new() { BaseUrl = new Uri(url), ApiKey = apiKey };

    private static string Messages(Exception error) => error switch
    {
        AggregateException aggregate => string.Join(" | ", aggregate.InnerExceptions.Select(Messages)),
        { InnerException: { } inner } => error.Message + " | " + Messages(inner),
        _ => error.Message,
    };
}
