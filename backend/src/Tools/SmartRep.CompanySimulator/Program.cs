using System.Text.Json.Serialization;
using Scalar.AspNetCore;
using SmartRep.CompanySimulator.Contract;
using SmartRep.CompanySimulator.Legacy;
using SmartRep.CompanySimulator.Systems;
using SmartRep.CompanySimulator.Systems.Accounting;
using SmartRep.CompanySimulator.Systems.Crm;
using SmartRep.CompanySimulator.Systems.Inventory;
using SmartRep.CompanySimulator.Systems.Sales;

// ============================================================================
// محاكي أنظمة الشركة (ADR-0004، والفرضية 5 في وثيقة المتطلبات): الموارد البشرية، المحاسبة، المخزون، العملاء،
// المبيعات — كل نظام تحت /{system}/v1 ملتزماً بعقد التكامل v1 الذي سيلتزم به محوّل النظام الحقيقي.
// مستقل تماماً عن مشاريع المنصة لأنه يمثل نظاماً خارجياً. البيانات في الذاكرة.
// التشغيل: dotnet run --project src/Tools/SmartRep.CompanySimulator  ثم https://localhost:7201/scalar
// ============================================================================

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddContractDocuments();

// أخطاء ربط الطلب (رأس مفقود، جسم غير صالح) بصيغة ProblemDetails كبقية أخطاء العقد
builder.Services.AddProblemDetails();

// الأرقام أرقام في العقد (لا «رقم أو نص»): كما يرسلها نظام حقيقي، وكما يصفها المستند المنشور
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddSingleton<Inbox>();
builder.Services.AddSingleton<AccountingStore>();
builder.Services.AddSingleton<ReceivablesStore>();
builder.Services.AddSingleton<InventoryStore>();
builder.Services.AddSingleton<SalesStore>();
builder.Services.AddSingleton<CrmStore>();
builder.Services.AddSingleton<LegacyErpStore>();

var app = builder.Build();
app.MapOpenApi();
app.MapScalarApiReference(options => options.AddDocument("v1", "المحاكي كاملاً").AddDocuments(CompanySystemsMap.Systems));

// حماية بمفتاح API كما تفعل أغلب أنظمة الشركات في تكاملاتها: في الرأس X-Api-Key أو Authorization: Bearer (العقد يقبل الاثنين)
var apiKey = app.Configuration["ApiKey"] ?? "simulator-dev-key";
string[] protectedPrefixes = ["/erp", CompanySystemsMap.ControlPrefix, .. CompanySystemsMap.Systems.Select(s => "/" + s)];
app.Use(async (context, next) =>
{
    if (protectedPrefixes.Any(p => context.Request.Path.StartsWithSegments(p)) && !ContractDocuments.IsAuthorized(context.Request, apiKey))
    {
        await TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "مفتاح الوصول مفقود أو غير صحيح",
            detail: "أرسل المفتاح في الرأس X-Api-Key أو Authorization: Bearer.").ExecuteAsync(context);
        return;
    }

    await next(context);
});

CompanySystemsMap.Map(app);
LegacyErp.Map(app);

app.Run();
