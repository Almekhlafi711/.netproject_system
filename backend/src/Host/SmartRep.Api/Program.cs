using Serilog;
using SmartRep.Api.Extensions;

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

// ---------- الوحدات وخدماتها (جذر التركيب المشترك مع أداة بيانات العرض) ----------
var modules = builder.AddSmartRep();

// محاكاة ميدانية لعرض خريطة الفريق حية: بيئة التطوير فقط وبإعداد صريح (معطلة في الاختبارات)
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Demo:SimulateField"))
{
    builder.Services.AddHostedService<DemoFieldSimulator>();
}

var app = builder.Build();

// الإعدادات تُفحص قبل أي عمل على القاعدة (القرار T-3): إعداد ناقص أو خاطئ يوقف التشغيل برسالة تسمّي المفتاح.
// ValidateOnStart وحده لا يكفي هنا لأنه يعمل عند RunAsync، أي بعد تهيئة القاعدة
app.Services.GetService<Microsoft.Extensions.Options.IStartupValidator>()?.Validate();

// تهيئة القاعدة أولاً (Migrations + الزرع)، لأن تسجيل مهام Hangfire يحتاج القاعدة موجودة
await app.InitializeDatabaseAsync(modules);

// ---------- خط معالجة الطلبات (الترتيب مهم) ----------
app.UseApiPipeline();
app.MapApiEndpoints(modules);
app.MapOperationalEndpoints(modules);

await app.RunAsync();

/// <summary>معرّف لمشروع اختبارات التكامل (WebApplicationFactory).</summary>
public partial class Program;
