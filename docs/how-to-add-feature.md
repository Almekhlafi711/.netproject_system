# دليل إضافة ميزة جديدة

المثال: إضافة «قاعدة خصم» في وحدة Catalog (FR-04). وحدة **Organization** هي المرجع الكامل الذي يُنسخ منه.
الأصناف وقوائم الأسعار والعملاء نسخ من الـ ERP لا تُنشأ في المنصة (ADR-0009)؛ ميزة على بيانات يملكها الـ ERP تمر بالمحوّل والمزامنة ([docs/integration](integration/README.md)) لا بأمر إنشاء.

## 1) الكيان في طبقة النطاق
`src/Modules/Catalog/SmartRep.Catalog.Domain/Discounts/DiscountRule.cs`

- يرث `AuditableAggregateRoot`، فيحصل تلقائياً على: التدقيق، والحذف المنطقي، و rowversion.
- الخصائص `private set`، والتعديل يتم فقط عبر دوال الكيان التي تطبّق قواعد العمل.
- دالة `static Create(...)` للإنشاء، ورفع حدث `Raise(new DiscountRuleCreatedDomainEvent(...))` إن احتاجت وحدة أخرى أن تعرف.
- الأخطاء في `CatalogErrors` برموز ثابتة ورسائل عربية، ومخالفات قواعد العمل تبدأ برقم القاعدة: `BR-05.BelowMinimumPrice`.

## 2) الجدول في البنية التحتية
- أضف `DbSet<DiscountRule> DiscountRules` إلى `ICatalogDbContext` وإلى `CatalogDbContext`.
- أنشئ `DiscountRuleConfiguration : IEntityTypeConfiguration<DiscountRule>` في `Persistence/Configurations` (الأطوال، الفهارس الفريدة المرشَّحة بـ `[IsDeleted] = 0`).
- أضف مرشح نطاق البيانات في `OnModelCreating` إن كان الكيان مرتبطاً بفرع أو فريق أو مندوب.

## 3) حالة الاستخدام (Vertical Slice) في ملف واحد
`SmartRep.Catalog.Application/Discounts/CreateDiscountRule.cs` يحتوي:
```csharp
public sealed record CreateDiscountRuleCommand(...) : ICommand<Guid>;
internal sealed class CreateDiscountRuleValidator : AbstractValidator<CreateDiscountRuleCommand> { ... }
internal sealed class CreateDiscountRuleHandler(...) : ICommandHandler<CreateDiscountRuleCommand, Guid> { ... }
```
لا حاجة لأي تسجيل يدوي: المعالج والمحقق يُكتشفان تلقائياً، ويُلفّان بالتحقق والتسجيل.

## 4) نقطة الـ API
في `CatalogEndpoints.cs`:
```csharp
discounts.MapPost("", async (CreateDiscountRuleCommand cmd, ICommandHandler<CreateDiscountRuleCommand, Guid> h, CancellationToken ct) =>
        (await h.Handle(cmd, ct)).ToCreated(id => $"/api/v1/catalog/discounts/{id}"))
    .RequirePermission(Permissions.Catalog.PricesManage)
    .WithName("CreateDiscountRule")
    .WithSummary("إضافة قاعدة خصم");
```
الصلاحية يجب أن تكون معرّفة في `Permissions.cs` ومضافة لأدوارها الافتراضية.

## 5) الـ Migration
```powershell
dotnet ef migrations add AddDiscountRules `
  --project src/Modules/Catalog/SmartRep.Catalog.Infrastructure `
  --startup-project src/Host/SmartRep.Api `
  --context CatalogDbContext `
  --output-dir Persistence/Migrations
```

## 6) أول مرة فقط لكل وحدة جديدة
- أضف `new CatalogModule()` إلى قائمة الوحدات في `CompositionExtensions.CreateModules` (`src/Host/SmartRep.Api/Extensions`).
- أضف `MigrateAsync` لسياقها في `DatabaseInitializer.cs`.
- أضف اسمها إلى `LayerTests.Modules` في اختبارات المعمارية.
- بيانات العرض لها في أداة `src/Tools/SmartRep.DemoData` لا في الوحدة ولا في الخادم ([docs/demo-data](demo-data/README.md)).

## 7) الاختبارات
- قواعد الكيان في `tests/SmartRep.UnitTests/Catalog/`.
- السلسلة الكاملة (صلاحية، تحقق، نطاق) في `tests/SmartRep.IntegrationTests/`.

## قواعد التعليقات
- أسماء الكود بالإنجليزية، والتعليقات بالعربية تشرح **لماذا** لا **ماذا**.
- كل قاعدة عمل تُذكر برمزها: `// BR-06: ...` حتى يمكن تتبع المتطلب من الوثيقة إلى الكود.
