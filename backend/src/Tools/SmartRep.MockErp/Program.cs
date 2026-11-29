using System.Collections.Concurrent;
using Scalar.AspNetCore;

// ============================================================================
// Mock ERP: نظام ERP وهمي يلتزم بعقد التكامل نفسه الذي سيلتزم به النظام الحقيقي.
// البيانات في الذاكرة ومولّدة لشركة توزيع يمنية تجريبية.
// التشغيل: dotnet run --project src/Tools/SmartRep.MockErp  ثم https://localhost:7201/scalar
// ============================================================================

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddSingleton<ErpStore>();

var app = builder.Build();
app.MapOpenApi();
app.MapScalarApiReference();

// حماية بسيطة بمفتاح API كما تفعل أغلب أنظمة ERP في تكاملاتها
var apiKey = app.Configuration["ApiKey"] ?? "mock-erp-dev-key";
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/erp")
        && !string.Equals(context.Request.Headers["X-Api-Key"], apiKey, StringComparison.Ordinal))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    await next(context);
});

var erp = app.MapGroup("/erp/v1").WithTags("ERP v1");

erp.MapGet("/customers", (DateTime? changedSince, ErpStore store) =>
    store.Customers.Where(c => changedSince is null || c.ModifiedAtUtc > changedSince));

erp.MapGet("/products", (DateTime? changedSince, ErpStore store) =>
    store.Products.Where(p => changedSince is null || p.ModifiedAtUtc > changedSince));

erp.MapGet("/prices", (DateTime? changedSince, ErpStore store) =>
    store.Prices.Where(p => changedSince is null || p.ModifiedAtUtc > changedSince));

erp.MapGet("/stock-balances", (string warehouse, ErpStore store) =>
    store.Products.Select((p, i) => new StockBalance(p.ExternalId, warehouse, 500 + (i * 37 % 400))));

// BR-21: الدفعة نفسها لا تُرحَّل مرتين. نحفظ معرّفات الدفعات المستلمة ونرد «مرحّلة مسبقاً» عند التكرار
erp.MapPost("/batches", (Batch batch, ErpStore store) =>
{
    if (batch.Lines.Count == 0)
    {
        return Results.BadRequest(new BatchResult(batch.BatchId, false, false, null, "الدفعة فارغة."));
    }

    var reference = $"JV-{DateTime.UtcNow:yyyyMMdd}-{store.PostedBatches.Count + 1:D5}";
    var added = store.PostedBatches.TryAdd(batch.BatchId, reference);
    return Results.Ok(new BatchResult(batch.BatchId, true, !added, store.PostedBatches[batch.BatchId], null));
});

app.Run();

// ---------------------------------------------------------------------------
// عقد البيانات (مطابق لعقد IErpConnector في وحدة التكامل)
// ---------------------------------------------------------------------------
internal sealed record Customer(string ExternalId, string Code, string Name, string? Phone, string? Address, decimal CreditLimit, decimal? Latitude, decimal? Longitude, bool IsActive, DateTime ModifiedAtUtc);

internal sealed record Product(string ExternalId, string Code, string Name, string Unit, decimal UnitCost, bool IsActive, DateTime ModifiedAtUtc);

internal sealed record ProductPrice(string ProductExternalId, string PriceListCode, decimal Price, decimal MinPrice, DateTime ModifiedAtUtc);

internal sealed record StockBalance(string ProductExternalId, string WarehouseCode, decimal Quantity);

internal sealed record BatchLine(string DocumentType, string DocumentNumber, DateTime DocumentDateUtc, string? CustomerExternalId, decimal Amount);

internal sealed record Batch(Guid BatchId, string BranchCode, DateOnly BusinessDate, IReadOnlyList<BatchLine> Lines);

internal sealed record BatchResult(Guid BatchId, bool Accepted, bool AlreadyPosted, string? ErpReference, string? Error);

/// <summary>بيانات تجريبية ثابتة (نفس البيانات في كل تشغيل) لتسهيل الاختبار.</summary>
internal sealed class ErpStore
{
    private static readonly DateTime Seeded = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly string[] Shops =
    [
        "بقالة الأمانة", "سوبرماركت السعيد", "مركز الوفاء التجاري", "بقالة النور", "مؤسسة الريان",
        "سوبرماركت الخير", "بقالة الهدى", "مركز البركة", "تموينات الصفا", "بقالة المدينة",
    ];

    private static readonly (string Code, string Name, string Unit, decimal Cost, decimal Price)[] Items =
    [
        ("P001", "زيت طبخ 1.5 لتر", "كرتون", 9800m, 11500m),
        ("P002", "أرز بسمتي 10 كجم", "كيس", 14500m, 16800m),
        ("P003", "سكر 50 كجم", "كيس", 26000m, 28500m),
        ("P004", "حليب بودرة 2.5 كجم", "علبة", 11200m, 13900m),
        ("P005", "شاي أسود 450 جم", "كرتون", 15800m, 18900m),
        ("P006", "معكرونة 400 جم", "كرتون", 7200m, 8600m),
        ("P007", "مياه معدنية 750 مل", "كرتون", 1900m, 2400m),
        ("P008", "صابون غسيل 3 كجم", "كرتون", 8800m, 10900m),
    ];

    public ErpStore()
    {
        // إحداثيات حول صنعاء لاختبار التحقق الجغرافي من الزيارات لاحقاً
        Customers = Shops.Select((name, i) => new Customer(
            $"C{i + 1:D4}", $"CUS-{i + 1:D3}", name, $"77{i:D7}", "صنعاء", 500_000m + (i * 100_000m),
            15.35m + (i * 0.004m), 44.20m + (i * 0.005m), true, Seeded.AddDays(i))).ToList();

        Products = Items.Select((p, i) => new Product($"I{i + 1:D4}", p.Code, p.Name, p.Unit, p.Cost, true, Seeded)).ToList();

        Prices = Items.Select((p, i) => new ProductPrice($"I{i + 1:D4}", "RETAIL", p.Price, p.Cost * 1.03m, Seeded)).ToList();
    }

    public IReadOnlyList<Customer> Customers { get; }

    public IReadOnlyList<Product> Products { get; }

    public IReadOnlyList<ProductPrice> Prices { get; }

    public ConcurrentDictionary<Guid, string> PostedBatches { get; } = new();
}
