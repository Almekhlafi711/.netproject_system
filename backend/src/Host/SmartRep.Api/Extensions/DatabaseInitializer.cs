using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Infrastructure.Persistence;
using SmartRep.Customers.Infrastructure.Persistence;
using SmartRep.Planning.Infrastructure.Persistence;
using SmartRep.Governance.Infrastructure;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.Identity.Infrastructure;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Persistence.Documentation;
using SmartRep.Notifications.Infrastructure.Persistence;
using SmartRep.Organization.Infrastructure;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.Api.Extensions;

/// <summary>إعدادات الزرع الأولي (قسم "Seed"). كلمات المرور تأتي من user-secrets أو متغيرات البيئة فقط.</summary>
public sealed class SeedOptions
{
    public bool MigrateOnStartup { get; init; }

    public string CompanyCode { get; init; } = "DEMO";

    public string CompanyName { get; init; } = "شركة التوزيع";

    public string AdminUserName { get; init; } = "admin";

    public string? AdminPassword { get; init; }
}

/// <summary>الشركة والفرع الرئيسي كما أنشأهما زرع النظام.</summary>
public sealed record SystemSeedResult(Guid CompanyId, Guid HqBranchId);

/// <summary>
/// نقطة توسعة لبيانات العرض (المرحلة 0.5). الخادم لا يسجّل لها تنفيذاً أبداً، فمسار تشغيله يزرع بيانات النظام وحدها
/// (الأدوار والصلاحيات، السياسات، الشركة والفرع الرئيسي، المسؤول، معاملات التكلفة). تسجّلها أداة SmartRep.DemoData
/// واختبارات التكامل فقط، وتُستدعى في بيئة التطوير وحدها بعد زرع النظام وقبل معاملات التكلفة.
/// </summary>
public interface IDevelopmentDataSeeder
{
    Task SeedAsync(IServiceProvider services, SystemSeedResult system, CancellationToken cancellationToken);
}

/// <summary>
/// تهيئة قاعدة البيانات عند التشغيل: تطبيق الـ Migrations لكل وحدة بالترتيب، ثم الزرع الأولي.
/// في الإنتاج يُفضَّل تعطيل MigrateOnStartup وتطبيق سكربت SQL مُراجَع بمستخدم له صلاحيات تعديل البنية،
/// لأن مستخدم التطبيق نفسه يجب ألا يملك صلاحية تغيير الجداول (مبدأ أقل الصلاحيات).
/// </summary>
public static partial class DatabaseInitializer
{
    /// <summary>
    /// قواعد بيانات الوحدات بترتيب تطبيق الـ Migrations: الحوكمة أولاً لأنها تُنشئ جدول التدقيق الذي تكتب فيه
    /// بقية الوحدات أثناء زرعها، ثم الهيكل والهوية، ثم الوحدات التي تعتمد عليها.
    /// </summary>
    private static readonly Type[] ModuleDatabases =
    [
        typeof(GovernanceDbContext),
        typeof(OrganizationDbContext),
        typeof(SmartRepIdentityDbContext),
        typeof(NotificationsDbContext),
        typeof(CatalogDbContext),
        typeof(CustomersDbContext),
        typeof(PlanningDbContext),
        typeof(SmartRep.Field.Infrastructure.Persistence.FieldDbContext),
        typeof(SmartRep.Inventory.Infrastructure.Persistence.InventoryDbContext),
        typeof(SmartRep.Sales.Infrastructure.Persistence.SalesDbContext),
        typeof(SmartRep.Distribution.Infrastructure.Persistence.DistributionDbContext),
        typeof(SmartRep.Profitability.Infrastructure.Persistence.ProfitabilityDbContext),
        typeof(SmartRep.Integration.Infrastructure.Persistence.IntegrationDbContext),
    ];

    public static async Task InitializeDatabaseAsync(this WebApplication app, IEnumerable<IModule> modules)
    {
        var options = app.Configuration.GetSection("Seed").Get<SeedOptions>() ?? new SeedOptions();
        if (!options.MigrateOnStartup)
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<SeedOptions>>();
        var ct = app.Lifetime.ApplicationStopping;

        foreach (var database in ModuleDatabases)
        {
            await ((DbContext)services.GetRequiredService(database)).Database.MigrateAsync(ct);
        }

        var moduleNames = string.Join(", ", modules.Select(m => m.Name));
        LogMigrated(logger, moduleNames);

        await DocumentDatabaseAsync(services, logger, ct);

        await services.GetRequiredService<GovernanceSeeder>().SeedAsync(ct);
        var (companyId, hqBranchId) = await services.GetRequiredService<OrganizationSeeder>()
            .SeedAsync(options.CompanyCode, options.CompanyName, ct);

        var identity = services.GetRequiredService<IdentitySeeder>();
        await identity.SeedRolesAsync(ct);

        if (string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            LogMissingAdminPassword(logger);
        }
        else if (await identity.EnsureUserAsync(
                     new SeedUser(options.AdminUserName, "مسؤول النظام", Roles.SystemAdmin, ScopeLevel.None, hqBranchId, null),
                     companyId,
                     options.AdminPassword,
                     mustChangePassword: !app.Environment.IsDevelopment()))
        {
            LogAdminCreated(logger, options.AdminUserName);
        }

        // بيانات العرض ليست من مسار التشغيل: تزرعها أداة SmartRep.DemoData (أو اختبارات التكامل) إن سجّلت نفسها، وفي
        // بيئة التطوير وحدها. الخادم نفسه لا يسجّل أي زارع عرض
        var demoSeeder = app.Environment.IsDevelopment() ? services.GetService<IDevelopmentDataSeeder>() : null;
        var demo = demoSeeder is not null;
        if (demoSeeder is not null)
        {
            await demoSeeder.SeedAsync(services, new SystemSeedResult(companyId, hqBranchId), ct);
            LogDemoSeeded(logger, demoSeeder.GetType().FullName ?? demoSeeder.GetType().Name);
        }

        // معاملات التكلفة الأولى، ثم احتساب ربحية ما سبق من عمليات بالمحرك نفسه (يتخطى المحتسب، فهو آمن للتكرار)
        var profitability = services.GetRequiredService<SmartRep.Profitability.Infrastructure.ProfitabilitySeeder>();
        await profitability.SeedParametersAsync(companyId, demo, ct);
        await profitability.BackfillAsync(companyId, ct);
    }

    /// <summary>
    /// يكتب الوصف العربي لكل schema وجدول وعمود في القاعدة (MS_Description) من تعليقات الكود، بعد الـ Migrations.
    /// آمن للتكرار: يحدّث ما تغيّر فقط. ما بقي بلا وصف يُسجَّل تحذيراً ليُستكمل تعليقه في الكود.
    /// </summary>
    private static async Task DocumentDatabaseAsync(IServiceProvider services, ILogger logger, CancellationToken ct)
    {
        var written = 0;
        var missing = new List<string>();
        foreach (var database in ModuleDatabases)
        {
            var context = (DbContext)services.GetRequiredService(database);
            var result = await SchemaDocumentation.SyncAsync(context, ((IModuleDbContext)context).Schema, ct);
            written += result.Written;
            missing.AddRange(result.Missing);
        }

        LogDocumented(logger, written);
        if (missing.Count > 0)
        {
            LogUndocumented(logger, missing.Count, string.Join(", ", missing));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database documentation synced: {Written} descriptions written or updated")]
    private static partial void LogDocumented(ILogger logger, int written);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} database objects have no Arabic description; add /// comments: {Objects}")]
    private static partial void LogUndocumented(ILogger logger, int count, string objects);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrated for modules: {Modules}")]
    private static partial void LogMigrated(ILogger logger, string modules);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed:AdminPassword is not configured; the initial admin user was not created. Set it with dotnet user-secrets.")]
    private static partial void LogMissingAdminPassword(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Development demo data seeded by {Seeder}.")]
    private static partial void LogDemoSeeded(ILogger logger, string seeder);

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial admin user '{UserName}' created.")]
    private static partial void LogAdminCreated(ILogger logger, string userName);
}
