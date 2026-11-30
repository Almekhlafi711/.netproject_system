using Scalar.AspNetCore;
using SmartRep.CompanySimulator.Contract;
using SmartRep.CompanySimulator.Legacy;
using SmartRep.CompanySimulator.Systems;
using SmartRep.CompanySimulator.Systems.Accounting;
using SmartRep.CompanySimulator.Systems.Sales;

// ============================================================================
// محاكي أنظمة الشركة (ADR-0004، والفرضية 5 في وثيقة المتطلبات): الموارد البشرية، المحاسبة، المخزون، العملاء،
// المبيعات — كل نظام تحت /{system}/v1 ملتزماً بعقد التكامل v1 الذي سيلتزم به محوّل النظام الحقيقي.
// مستقل تماماً عن مشاريع المنصة لأنه يمثل نظاماً خارجياً. البيانات في الذاكرة.
// التشغيل: dotnet run --project src/Tools/SmartRep.CompanySimulator  ثم https://localhost:7201/scalar
// ============================================================================

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddSingleton<Inbox>();
builder.Services.AddSingleton<AccountingStore>();
builder.Services.AddSingleton<SalesStore>();
builder.Services.AddSingleton<LegacyErpStore>();

var app = builder.Build();
app.MapOpenApi();
app.MapScalarApiReference();

// حماية بمفتاح API في الرأس X-Api-Key كما تفعل أغلب أنظمة الشركات في تكاملاتها
var apiKey = app.Configuration["ApiKey"] ?? "simulator-dev-key";
string[] protectedPrefixes = ["/erp", CompanySystemsMap.ControlPrefix, .. CompanySystemsMap.Systems.Select(s => "/" + s)];
app.Use(async (context, next) =>
{
    if (protectedPrefixes.Any(p => context.Request.Path.StartsWithSegments(p))
        && !string.Equals(context.Request.Headers["X-Api-Key"], apiKey, StringComparison.Ordinal))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    await next(context);
});

CompanySystemsMap.Map(app);
LegacyErp.Map(app);

app.Run();
