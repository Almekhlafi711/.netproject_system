using Microsoft.Data.SqlClient;
using SmartRep.Api.Extensions;

namespace SmartRep.DemoData;

/// <summary>
/// نقطة تشغيل الأداة: <c>dotnet run --project src/Tools/SmartRep.DemoData</c>.
/// تطبّق الـ Migrations وزرع النظام كما يفعل الخادم تماماً، ثم بيانات العرض، على قاعدة التطوير المضبوطة في
/// أسرار التطوير (ConnectionStrings:Database). آمنة للتكرار: لا تضاعف شيئاً على قاعدة مزروعة سابقاً.
/// لبناء عرض كامل (مع تاريخ سعر الوقود) شغّلها على قاعدة جديدة قبل أول تشغيل للخادم.
/// </summary>
internal static class DemoDataTool
{
    private const string AllowRemoteFlag = "--allow-remote";

    public static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [.. args.Where(a => a != AllowRemoteFlag)],

            // بيئة التطوير دائماً: زارع العرض لا يُستدعى في غيرها، والأسرار تُقرأ من user-secrets
            EnvironmentName = Environments.Development,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:MigrateOnStartup"] = "true" });
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

        var connection = builder.Configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connection))
        {
            await Console.Error.WriteLineAsync("ConnectionStrings:Database غير مضبوط. اضبطه بـ dotnet user-secrets في مشروع SmartRep.Api.");
            return 2;
        }

        var target = new SqlConnectionStringBuilder(connection);
        if (!IsLocal(target.DataSource) && !args.Contains(AllowRemoteFlag))
        {
            await Console.Error.WriteLineAsync(
                $"رُفض: الخادم «{target.DataSource}» ليس محلياً. بيانات العرض لا تُزرع إلا في قاعدة تطوير محلية ({AllowRemoteFlag} لتجاوز ذلك عمداً).");
            return 3;
        }

        if (string.IsNullOrWhiteSpace(builder.Configuration[DemoCompanySeeder.PasswordKey]))
        {
            await Console.Error.WriteLineAsync($"{DemoCompanySeeder.PasswordKey} غير مضبوط. اضبطه بـ dotnet user-secrets في مشروع SmartRep.Api.");
            return 2;
        }

        var modules = builder.AddSmartRep();
        builder.Services.AddDemoData();

        await using var app = builder.Build();
        await Console.Out.WriteLineAsync($"زرع بيانات العرض في القاعدة «{target.InitialCatalog}» على «{target.DataSource}»...");
        await app.InitializeDatabaseAsync(modules);
        await Console.Out.WriteLineAsync("اكتمل.");
        return 0;
    }

    private static bool IsLocal(string dataSource)
    {
        var server = dataSource.Split('\\', 2)[0].Trim().ToUpperInvariant();
        if (server.StartsWith("TCP:", StringComparison.Ordinal))
        {
            server = server[4..];
        }

        server = server.Split(',', 2)[0];
        return server is "." or "(LOCAL)" or "LOCALHOST" or "127.0.0.1" or "(LOCALDB)"
               || string.Equals(server, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}
