# معمارية المنصة الذكية لإدارة وتتبع المناديب وتحليل الربحية

> المرجع: [وثيقة المتطلبات](requirements/Final_Documentation.pdf). الرموز `FR-xx` و`NFR-xx` و`BR-xx` في الكود والتوثيق تشير إلى الأقسام 3.3.2 و3.3.3 و3.3.4 منها.

## 1. الصورة العامة

```
┌──────────────────────┐   ┌──────────────────────┐   ┌──────────────────────┐
│  تطبيق الويب (React) │   │ تطبيق المندوب (Expo) │   │ عملاء API خارجيون    │
│  الإدارة والمشرفون   │   │ مؤجل: هيكل فقط       │   │ يسحبون دفعات الأيام  │
└──────────┬───────────┘   └──────────┬───────────┘   └──────────┬───────────┘
           │  HTTPS + JWT              │ HTTPS + JWT              │ HTTPS + X-Api-Key
           └───────────────┬───────────┴──────────────────────────┘
                           ▼
          ┌──────────────────────────────────────────┐      ┌──────────────────────┐
          │        SmartRep.Api  (ASP.NET Core 10)    │ ───► │  أنظمة الشركة (ERP)  │
          │  Auth → Permission → Rate limit → Scope   │ ◄─── │ المحاسبة، المبيعات…  │
          │ ┌────────┬────────┬────────┬────────────┐ │      │ المحاكي في التطوير   │
          │ │Identity│  Org   │  Gov   │ … 10 وحدات │ │      └──────────────────────┘
          │ └────────┴────────┴────────┴────────────┘ │  ← Modular Monolith (13 وحدة)
          │  Outbox workers · Hangfire jobs · SignalR │
          └────────────────────┬─────────────────────┘
                               ▼
                  ┌─────────────────────────┐
                  │   SQL Server 2022       │
                  │ schema لكل وحدة + RLS   │
                  │ Ledger لسجل التدقيق     │
                  └─────────────────────────┘
```

- **أنظمة الشركة** تملك بياناتها الأساسية (الفروع الآن، ثم الموظفون والأصناف والعملاء والمستودعات): يسحبها الخادم
  بالمزامنة عبر منفذ محايد (`ICompanySystemsClient`)، ويرفع إليها ما ينشئه (ADR-0004، ADR-0007). في التطوير والاختبارات
  يقوم مقامها `SmartRep.CompanySimulator`.
- **عملاء الـ API الخارجيون** لا يدخلون بجلسة مستخدم: لكل نظام عميل بمفتاح يُخزَّن مجزّأً ونطاقات محددة (ADR-0003).
- **تطبيق المندوب** مؤجل بقرار؛ المجلد `frontend/apps/mobile` هيكل فقط، والتتبع يعمل الآن من المتصفح.

## 2. لماذا Modular Monolith؟

تطبيق واحد يُنشر مرة واحدة، لكنه مقسّم داخلياً إلى **وحدات (Modules) مستقلة**، ولكل وحدة:

- **schema خاص بها** في قاعدة البيانات (`org`، `identity`، `gov`، `sales`، …).
- **DbContext خاص بها**، فلا تستطيع وحدة قراءة جداول وحدة أخرى.
- **أربع طبقات** (Clean Architecture).

النتيجة: سهولة التطوير والنشر كأي تطبيق عادي، مع حدود واضحة تسمح بفصل أي وحدة لاحقاً إلى خدمة مستقلة (Microservice) دون إعادة كتابتها. اختبارات المعمارية (`tests/SmartRep.ArchitectureTests`) تمنع كسر هذه الحدود. التفاصيل في [ADR-0001](adr/0001-modular-monolith.md).

## 3. الطبقات داخل كل وحدة

| الطبقة | المشروع | المحتوى | يعتمد على |
|---|---|---|---|
| Domain | `SmartRep.X.Domain` | الكيانات، قواعد العمل، أحداث النطاق، الأخطاء | SharedKernel فقط |
| Application | `SmartRep.X.Application` | الأوامر والاستعلامات (CQRS)، المحققات، الـ DTOs | Domain + Abstractions |
| Presentation | `SmartRep.X.Presentation` | نقاط الـ API (Minimal APIs) + الصلاحيات | Application |
| Infrastructure | `SmartRep.X.Infrastructure` | DbContext، إعدادات الجداول، الـ Migrations، تسجيل الوحدة | الكل |

**اتجاه الاعتماد دائماً نحو الداخل:** النطاق لا يعرف قاعدة البيانات ولا HTTP، فتُختبر قواعد العمل بسرعة دون أي بنية تحتية.

## 4. رحلة طلب واحد (مثال: إنشاء منطقة بيعية)

```
POST /api/v1/org/territories
 │
 ├─ SecurityHeadersMiddleware      رؤوس الأمان
 ├─ Authentication (JWT)           التوقيع + الصلاحية الزمنية + بصمة الأمان (NFR-05)
 ├─ Authorization                  RequirePermission("org.structure.manage")  ← 403
 ├─ RateLimiter                    حد الطلبات لكل مستخدم                      ← 429
 ├─ Endpoint (StructureEndpoints)  يربط الطلب بـ CreateTerritoryCommand
 ├─ LoggingDecorator               يسجل الاسم والمدة والنتيجة
 ├─ ValidationDecorator            FluentValidation                          ← 400
 ├─ CreateTerritoryHandler         الفرع ضمن نطاق المستخدم (وإلا 404)، والرمز غير مكرر ← 409
 └─ SaveChanges
     ├─ AuditableEntityInterceptor  CreatedBy / CreatedAt
     ├─ AuditTrailInterceptor       سطر في gov.AuditLogs (نفس المعاملة)        FR-37
     ├─ InsertOutboxMessages        أحداث النطاق إن وُجدت ← org.OutboxMessages
     └─ SessionContextInterceptor   SESSION_CONTEXT لـ Row-Level Security    NFR-06
 ← 201 Created + Location
```

بعدها بثوانٍ يلتقط `OutboxBackgroundService` الأحداث ويستدعي معالجيها في الخلفية.

## 5. الأمان

| التهديد | الحماية | المكان |
|---|---|---|
| تخمين كلمات المرور | قفل الحساب بعد 5 محاولات، حد 10 طلبات دخول/دقيقة لكل IP، رسالة موحدة لا تكشف وجود المستخدم، زمن استجابة متساوٍ | `Login.cs`، `SecurityExtensions.cs` |
| سرقة التوكن | توكن وصول 15 دقيقة، توكن تجديد مجزّأ (SHA-256) ودوّار مع كشف إعادة الاستخدام ومربوط بالجهاز | `RefreshSession.cs`، `RefreshToken.cs` |
| XSS يسرق الجلسة (الويب) | توكن التجديد في Cookie بخاصية HttpOnly + Secure + SameSite=Strict، وتوكن الوصول في الذاكرة فقط | `AuthEndpoints.cs` |
| بقاء صلاحية مستخدم موقوف | بصمة الأمان تُفحص مع كل طلب (مع تخزين مؤقت لدقيقتين، ويُبطل فوراً عند التغيير) | `TokenStampValidator.cs` |
| الوصول لبيانات خارج النطاق | مرشحات EF Core على كل استعلام، ومعها Row-Level Security في SQL Server كدفاع ثانٍ | `OrganizationDbContext.cs`، `SessionContextInterceptor.cs` |
| تجاوز الصلاحيات | صلاحية لكل Endpoint، وسياسة افتراضية تتطلب تسجيل الدخول (Secure by default) | `PermissionAuthorization.cs` |
| كشف التكلفة لغير أهلها | كل حقل تكلفة أو هامش أو قيمة مخزون معلَّم `[property: CostData]` يُحذف من استجابة HTTP لمن لا يملك `catalog.cost.read` (مُعدِّل JSON واحد، والعقد يعلّمه اختيارياً)، ونقاط الربحية مغلقة دونها، واختبار معمارية يُفشل أي حقل تكلفة في استجابة بلا علامة (F3.13) | `CostDataFilter.cs`، `CostDataTests.cs` |
| تضارب المصالح | فصل المهام: BR-02، BR-03، والأزواج المتعارضة (FR-35) | `AccessPolicyGuard.cs`، `Permissions.cs` |
| العبث بسجل التدقيق | جدول Ledger للإضافة فقط، وإخفاء الحقول الحساسة | `AuditTrailInterceptor.cs` |
| تكرار العمليات بعد انقطاع الشبكة | ترويسة `Idempotency-Key` مع فهرس فريد | `Idempotency.cs`، `IdempotencyStore.cs` |
| حقن SQL | EF Core بمعاملات دائماً، و FormattableString في SQL الخام | `DocumentNumbering.cs` |
| تسرب تفاصيل الأخطاء | ProblemDetails عام للأخطاء غير المتوقعة، والتفاصيل في السجلات فقط | `GlobalExceptionHandler.cs` |
| الأسرار في الكود | user-secrets / متغيرات البيئة، والتحقق منها عند التشغيل | `JwtOptions.cs` |

## 6. قاعدة البيانات

- **المفاتيح:** `Guid` متسلسل بترتيب SQL Server (`SequentialGuid`) فلا يتفتت الفهرس المجمّع، و`rowversion` على كل Aggregate للتزامن المتفائل.
- **المال:** `decimal(18,4)` مع سياسة تقريب واحدة (`Money.Round`، NFR-10).
- **الحذف:** منطقي للبيانات المرجعية. المستندات المرحّلة لا تُحذف ولا تُعدَّل، بل تُعكس بمستند (NFR-08).
- **الترقيم الرسمي:** `gov.DocumentSequences` بقفل `UPDLOCK/HOLDLOCK` داخل معاملة المستند (FR-09).
- **سجل التدقيق:** `gov.AuditLogs` تملكه وحدة الحوكمة، وتكتب فيه كل الوحدات في نفس معاملتها. كل كيان في Domain مدقق ما لم يحمل `[NotAudited("السبب")]`، والتابع يُكتب بجذره (`RootEntityType`/`RootEntityId`)، وما تكتبه المزامنة باسم `system:erp-sync`؛ والتعديل المباشر (`ExecuteUpdate`/SQL) لا يمس المدقق إلا بسطر صريح في معاملته (`IAuditTrail.Bulk`). الحكم لكل كيان في [`security/audit-coverage.md`](security/audit-coverage.md) المولَّدة، يحرسها `AuditCoverageTests` (F3.12).
- **Outbox:** جدول `OutboxMessages` في schema كل وحدة.
- **Hangfire:** في schema `hangfire`.

## 7. إضافة وحدة أو ميزة

راجع [دليل إضافة ميزة](how-to-add-feature.md).
