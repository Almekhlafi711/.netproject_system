using Serilog;
using SmartRep.Api.Extensions;
using SmartRep.Application.Abstractions;
using SmartRep.Catalog.Infrastructure;
using SmartRep.Customers.Infrastructure;
using SmartRep.Planning.Infrastructure;
using SmartRep.Field.Infrastructure;
using SmartRep.Inventory.Infrastructure;
using SmartRep.Governance.Infrastructure;
using SmartRep.Identity.Infrastructure;
using SmartRep.Infrastructure.Common;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Notifications.Infrastructure;
using SmartRep.Organization.Infrastructure;

// ============================================================================
// SmartRep API — المنصة الذكية لإدارة وتتبع المناديب وتحليل الربحية
// هذا الملف يقرأ كقائمة محتويات: كل خطوة في امتداد (Extension) مستقل داخل مجلد Extensions.
// ============================================================================

// ثقافة ثابتة للخادم كله: كل رقم في رسائل الأخطاء والأوصاف والتقارير بأرقام لاتينية وفاصل آلاف «,» مهما كانت
// إعدادات المنطقة في الجهاز المضيف (نظام ويندوز بالعربية قد يستخدم فواصل وأرقاماً أخرى).
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// ---------- الوحدات ----------
// إضافة وحدة جديدة للنظام = إضافة سطر واحد هنا. الترتيب مهم لإنشاء الجداول:
// الحوكمة أولاً (تملك جدول التدقيق الذي تكتب فيه كل الوحدات).
IModule[] modules =
[
    new GovernanceModule(),
    new OrganizationModule(),
    new IdentityModule(),
    new NotificationsModule(),
    new CatalogModule(),
    new CustomersModule(),
    new PlanningModule(),
    new FieldModule(),
    new InventoryModule(),
    new SmartRep.Sales.Infrastructure.SalesModule(),
    new SmartRep.Distribution.Infrastructure.DistributionModule(),
    new SmartRep.Profitability.Infrastructure.ProfitabilityModule(),
    new SmartRep.Integration.Infrastructure.IntegrationModule(),
];

builder.Services.AddInfrastructureCommon(builder.Configuration);
foreach (var module in modules)
{
    module.Register(builder.Services, builder.Configuration);
}

// بعد تسجيل كل المعالجات: نلفها بمغلِّفات التحقق والتسجيل
builder.Services.DecorateApplicationHandlers();

// القيم النصية للأنواع المعدودة في JSON ("Urgent" بدل 2): أوضح للواجهات ولا تنكسر بإعادة ترتيب القيم
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services
    .AddApiSecurity(builder.Configuration)
    .AddApiDocumentation()
    .AddObservability(builder.Configuration)
    .AddBackgroundJobs(builder.Configuration);

// محاكاة ميدانية لعرض خريطة الفريق حية: بيئة التطوير فقط وبإعداد صريح (معطلة في الاختبارات)
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Demo:SimulateField"))
{
    builder.Services.AddHostedService<DemoFieldSimulator>();
}

var app = builder.Build();

// تهيئة القاعدة أولاً (Migrations + الزرع)، لأن تسجيل مهام Hangfire يحتاج القاعدة موجودة
await app.InitializeDatabaseAsync(modules);

// ---------- خط معالجة الطلبات (الترتيب مهم) ----------
app.UseApiPipeline();
app.MapApiEndpoints(modules);
app.MapOperationalEndpoints(modules);

await app.RunAsync();

/// <summary>معرّف لمشروع اختبارات التكامل (WebApplicationFactory).</summary>
public partial class Program;
