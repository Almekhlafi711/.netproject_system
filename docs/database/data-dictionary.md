# قاموس البيانات

> مولَّد آلياً من قاعدة البيانات بالسكربت `scripts/database/generate-data-dictionary.ps1` بتاريخ 2026-12-12. لا يُعدَّل يدوياً:
> الأوصاف تُكتب تعليقات `///` في الكود، وتنقلها مزامنة التوثيق إلى القاعدة بعد كل Migration، ثم يُعاد توليد هذا الملف.

| الوحدات (schemas) | الجداول | الأعمدة | قيود CHECK | الفهارس | العلاقات |
|---|---|---|---|---|---|
| 13 | 119 | 1765 | 141 | 201 | 41 |

## الفهرس

- [`org`](#schema-org) — الهيكل التنظيمي: الشركات والفروع والمناطق البيعية وفرق المبيعات. (6 جداول)
- [`identity`](#schema-identity) — الهوية والصلاحيات: المستخدمون والأدوار وصلاحياتها، وجلسات الدخول والأجهزة وتاريخ نقل المستخدمين بين الفرق. (14 جدولاً)
- [`gov`](#schema-gov) — الحوكمة: سلاسل الاعتماد، وسجل التدقيق (Ledger للإضافة فقط)، والأرشيف المركزي بنسخه، وترقيم المستندات، وسياسات النظام. (13 جدولاً)
- [`notify`](#schema-notify) — المراسلات: المحادثات والرسائل والإشعارات وملاحظات الأداء على المناديب. (7 جداول)
- [`catalog`](#schema-catalog) — الأصناف وقوائم الأسعار وقواعد الخصم الكمّي. (7 جداول)
- [`crm`](#schema-crm) — العملاء والموزعون والوكلاء، وإسناد العملاء للمناديب، والعملاء المستهدفون قبل اعتمادهم. (7 جداول)
- [`planning`](#schema-planning) — التخطيط: خطط السير اليومية بمحطاتها، والأهداف البيعية الشهرية بمزيج فئاتها. (6 جداول)
- [`field`](#schema-field) — العمل الميداني: الرحلات ونقاط الموقع والزيارات والتنبيهات والمصروفات والعهد والإغلاق اليومي. (9 جداول)
- [`inv`](#schema-inv) — المخزون: المواقع (مستودعات وسيارات) والأرصدة والحركات وطلبات التحميل والتحويلات والجرد. (13 جدولاً)
- [`sales`](#schema-sales) — المبيعات المباشرة: الفواتير وأسطرها والمرتجعات وسندات القبض وتوزيعها والإشعارات الدائنة. (10 جداول)
- [`dist`](#schema-dist) — قناة الموزعين والوكلاء: طلبيات الشركاء وتحصيلها ومرتجعاتها والشحنات والحملات الترويجية. (10 جداول)
- [`profit`](#schema-profit) — الربحية: قيود ربح كل عملية بتكاليفها، ومعاملات التكلفة، وتكلفة الائتمان، والإنذارات، والتنبؤ والتوصيات. (9 جداول)
- [`erp`](#schema-erp) — التكامل مع نظام ERP: دفعات تصدير القيود المحاسبية، وعملاء الـ API الخارجيون بمفاتيحهم المجزأة. (8 جداول)

<a id="schema-org"></a>

## `org`

الهيكل التنظيمي: الشركات والفروع والمناطق البيعية وفرق المبيعات.

```mermaid
erDiagram
    Companies ||--o{ Branches : "CompanyId"
    Branches ||--o{ Teams : "BranchId"
    Companies ||--o{ Teams : "CompanyId"
    Territories |o--o{ Teams : "TerritoryId"
    Branches ||--o{ Territories : "BranchId"
    Companies ||--o{ Territories : "CompanyId"
```

### `org.Branches`

الفرع (FR-01): نسخة قراءة من مجال المحاسبة في نظام الـ ERP، برمز مركز تكلفته (ADR-0007). وحدة النطاق لمدير المبيعات: يرى بيانات فرعه فقط (الجدول 3-1). رمز الفرع يدخل في الترقيم الرسمي للمستندات (مثل INV-B01-2026-000123). لا يُنشأ ولا يُعدَّل ولا يُوقف في المنصة: كل ذلك من المزامنة وحدها، ولا يُحذف أبداً لأن تاريخ عملياته باقٍ. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا | FK → org.Companies | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(150) | لا |  | الاسم الظاهر للمستخدمين. |
| `City` | nvarchar(100) | نعم |  | المدينة. |
| `Address` | nvarchar(300) | نعم |  | العنوان النصي. |
| `Phone` | nvarchar(30) | نعم |  | رقم الهاتف. |
| `IsActive` | bit | لا |  | الفرع الموقوف في الـ ERP: لا عمليات جديدة فيه، وما أُنشئ قبل الإيقاف يُستكمل ويُرسل (القرار D4). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `CostCenterCode` | nvarchar(30) | نعم |  | رمز مركز التكلفة المحاسبي للفرع في الـ ERP. |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |

- قيد `CK_Branches_Code`: `(len([Code])>(0) AND NOT [Code] like N'%[^A-Za-z0-9-]%')`
- فهرس فريد `IX_Branches_CompanyId_Code` على (CompanyId, Code) حيث `([IsDeleted]=(0))`
- فهرس فريد `UX_Branches_External` على (CompanyId, SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `org.Companies`

الشركة: قمة الهيكل التنظيمي (شركة ← فرع ← منطقة ← فريق ← مندوب، القسم 3.9.1). ملفها (الاسم، الرقم الضريبي) نسخة قراءة من مجال المحاسبة في نظام الـ ERP (ADR-0007): لا يعدّله أحد في المنصة. التثبيت يُنشئ السجل برمز الشركة فقط، وتملأ المزامنة الأولى بياناته وتربطه بالـ ERP. — عدد السطور الحالي: 1

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Code` | nvarchar(20) | لا |  | رمز الشركة؛ يطابق رمزها في الـ ERP. |
| `Name` | nvarchar(200) | لا |  | الاسم الظاهر للمستخدمين. |
| `TaxNumber` | nvarchar(50) | نعم |  | الرقم الضريبي، يظهر في الفواتير الرسمية. مصدره الـ ERP وحده. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |

- قيد `CK_Companies_Code`: `(len([Code])>(0))`
- فهرس فريد `IX_Companies_Code` على (Code) حيث `([IsDeleted]=(0))`
- فهرس فريد `UX_Companies_External` على (SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `org.Teams`

فريق المبيعات بقيادة مشرف ميداني (FR-01: «إسناد المشرفين»). الفريق هو نطاق المشرف: يرى مناديب فريقه ويتابعهم على الخريطة ويعتمد طلباتهم (الجدول 3-1). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا | FK → org.Companies | منسوخ من الفرع عند الإنشاء لتطبيق مرشح نطاق الشركة مباشرة. |
| `BranchId` | uniqueidentifier | لا | FK → org.Branches | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TerritoryId` | uniqueidentifier | نعم | FK → org.Territories | المنطقة التي يغطيها الفريق غالباً (اختيارية لأن بعض الفرق تغطي أكثر من منطقة). |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(150) | لا |  | الاسم الظاهر للمستخدمين. |
| `SupervisorUserId` | uniqueidentifier | نعم |  | المشرف القائد (مرجع بالمعرّف لأن المستخدم في وحدة الهوية). لا يُكتب هنا مباشرة: هو انعكاس لتكليف المشرف في شاشة توزيع الفرق (المصدر الوحيد للعضوية في وحدة الهوية) يصل بحدث، فلا يختلف الهيكل عن نطاق التوكن. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Teams_Code`: `(len([Code])>(0))`
- فهرس فريد `IX_Teams_BranchId_Code` على (BranchId, Code) حيث `([IsDeleted]=(0))`
- فهرس `IX_Teams_CompanyId` على (CompanyId)
- فهرس `IX_Teams_SupervisorUserId` على (SupervisorUserId)
- فهرس `IX_Teams_TerritoryId` على (TerritoryId)

### `org.Territories`

المنطقة البيعية داخل الفرع (FR-01). تُستخدم في توزيع العملاء، وفي احتساب حصص «دعم المنطقة» من التكاليف الهيكلية، وفي مفاضلة القنوات بين الموزع والمناديب لكل منطقة (FR-32). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا | FK → org.Companies | منسوخ من الفرع عند الإنشاء ليُطبَّق مرشح نطاق الشركة مباشرة دون ربط بجدول الفروع. |
| `BranchId` | uniqueidentifier | لا | FK → org.Branches | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(150) | لا |  | الاسم الظاهر للمستخدمين. |
| `Description` | nvarchar(500) | نعم |  | وصف تفصيلي اختياري. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Territories_Code`: `(len([Code])>(0))`
- فهرس فريد `IX_Territories_BranchId_Code` على (BranchId, Code) حيث `([IsDeleted]=(0))`
- فهرس `IX_Territories_CompanyId` على (CompanyId)

### `org.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `org.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-identity"></a>

## `identity`

الهوية والصلاحيات: المستخدمون والأدوار وصلاحياتها، وجلسات الدخول والأجهزة وتاريخ نقل المستخدمين بين الفرق.

```mermaid
erDiagram
    Users ||--o{ PermissionGrants : "GrantedById"
    Users |o--o{ PermissionGrants : "RevokedById"
    Users ||--o{ PermissionGrants : "UserId"
    Users ||--o{ RefreshTokens : "UserId"
    Roles ||--o{ RoleClaims : "RoleId"
    Users ||--o{ UserClaims : "UserId"
    Users ||--o{ UserDevices : "UserId"
    Users ||--o{ UserLogins : "UserId"
    Roles ||--o{ UserRoles : "RoleId"
    Users ||--o{ UserRoles : "UserId"
    Users ||--o{ UserTokens : "UserId"
```

### `identity.PermissionGrants`

صلاحية إضافية تُمنح لموظف بعينه فوق صلاحيات وظيفته الأساسية (ADR-0006). يمنحها مسؤول النظام أو المدير العام بسبب مكتوب ومدة اختيارية، ويسحبها أيٌّ منهما بسبب كذلك. لا تُعدَّل ولا تُحذف: كل منح سجل مستقل يبقى أثراً يبيّن من منح ماذا لمن ولماذا ومتى انتهى، وإعادة المنح بعد السحب أو الانتهاء سجل جديد. — عدد السطور الحالي: 3

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | شركة الموظف الممنوح. |
| `UserId` | uniqueidentifier | لا | FK → identity.Users | الموظف الممنوح الصلاحية. |
| `Permission` | varchar(100) | لا |  | رمز الصلاحية الممنوحة من فهرس الصلاحيات. |
| `Reason` | nvarchar(300) | لا |  | سبب المنح كما كتبه المانح (إلزامي). |
| `GrantedById` | uniqueidentifier | لا | FK → identity.Users | مسؤول النظام أو المدير العام الذي منح الصلاحية. |
| `GrantedByName` | nvarchar(150) | لا |  | اسم المانح وقت المنح. |
| `GrantedAtUtc` | datetime2(7) | لا |  | وقت المنح (UTC). |
| `ExpiresAtUtc` | datetime2(7) | نعم |  | نهاية المدة (UTC)؛ فارغ = حتى تُسحب. |
| `Status` | nvarchar(10) | لا |  | الحالة المخزنة. «سارية» بعد تجاوز نهاية مدتها تُعامل منتهية فوراً، وتُسجَّل منتهية في المهمة الدورية. القيم المسموحة: Active = سارية (ما لم تتجاوز تاريخ انتهائها).، Revoked = سحبها مانح قبل انتهائها.، Expired = انتهت مدتها.. |
| `EndedAtUtc` | datetime2(7) | نعم |  | وقت انتهاء سريانها فعلاً، بالسحب أو بانتهاء المدة (UTC). |
| `RevokedById` | uniqueidentifier | نعم | FK → identity.Users | من سحب الصلاحية. |
| `RevokedByName` | nvarchar(150) | نعم |  | اسم من سحب الصلاحية وقت السحب. |
| `RevokeReason` | nvarchar(300) | نعم |  | سبب السحب (إلزامي عند السحب). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_PermissionGrants_Ended`: `([Status]=N'Active' AND [EndedAtUtc] IS NULL OR [Status]<>N'Active' AND [EndedAtUtc] IS NOT NULL)`
- قيد `CK_PermissionGrants_Expiry`: `([ExpiresAtUtc] IS NULL OR [ExpiresAtUtc]>[GrantedAtUtc])`
- قيد `CK_PermissionGrants_Reason`: `(len([Reason])>=(5))`
- قيد `CK_PermissionGrants_Revocation`: `([Status]=N'Revoked' AND [RevokedById] IS NOT NULL AND [RevokedByName] IS NOT NULL AND [RevokeReason] IS NOT NULL OR [Status]<>N'Revoked' AND [RevokedById] IS NULL AND [RevokedByName] IS NULL AND [RevokeReason] IS NULL)`
- قيد `CK_PermissionGrants_Status`: `([Status]=N'Expired' OR [Status]=N'Revoked' OR [Status]=N'Active')`
- فهرس `IX_PermissionGrants_CompanyId_GrantedAtUtc` على (CompanyId, GrantedAtUtc)
- فهرس `IX_PermissionGrants_Expiring` على (ExpiresAtUtc) حيث `([Status]=N'Active' AND [ExpiresAtUtc] IS NOT NULL)`
- فهرس `IX_PermissionGrants_GrantedById` على (GrantedById)
- فهرس `IX_PermissionGrants_RevokedById` على (RevokedById)
- فهرس فريد `UX_PermissionGrants_Active` على (UserId, Permission) حيث `([Status]=N'Active')`

### `identity.RefreshTokens`

توكن التجديد (Refresh Token): يسمح بالحصول على توكن وصول جديد دون إعادة إدخال كلمة المرور. إجراءات الحماية المطبّقة (توصيات OAuth 2.0 Security BCP): 1) لا نخزّن التوكن نفسه، بل تجزئته SHA-256 فقط. لو سُرقت القاعدة لا يمكن استخدام ما فيها. 2) التدوير (Rotation): كل استخدام يُبطل التوكن ويصدر بديلاً جديداً. 3) كشف إعادة الاستخدام: لو استُخدم توكن مُبطَل (أي أن نسخة منه سُرقت)، نُبطل «العائلة» كلها فيخرج المهاجم والمستخدم معاً، ويضطر المستخدم الحقيقي للدخول من جديد. — عدد السطور الحالي: 18

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `UserId` | uniqueidentifier | لا | FK → identity.Users | المستخدم المرتبط بالسجل. |
| `TokenHash` | nvarchar(100) | لا |  | تجزئة SHA-256 للتوكن بصيغة Base64. |
| `FamilyId` | uniqueidentifier | لا |  | كل التوكنات الناتجة عن نفس تسجيل الدخول تشترك في عائلة واحدة. |
| `DeviceId` | nvarchar(100) | لا |  | معرّف الجهاز الذي صدر له التوكن. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `ExpiresAtUtc` | datetime2(7) | لا |  | وقت انتهاء الصلاحية (UTC). |
| `CreatedByIp` | nvarchar(64) | نعم |  | عنوان IP عند الإصدار. |
| `RevokedAtUtc` | datetime2(7) | نعم |  | وقت إبطال التوكن (UTC). |
| `RevokedReason` | nvarchar(50) | نعم |  | سبب الإبطال (خروج، تدوير، اشتباه سرقة). |
| `ReplacedByTokenId` | uniqueidentifier | نعم |  | التوكن الذي حل محله عند التدوير؛ إعادة استخدام توكن مُستبدل تُبطل العائلة كلها. |

- فهرس `IX_RefreshTokens_FamilyId` على (FamilyId)
- فهرس فريد `IX_RefreshTokens_TokenHash` على (TokenHash)
- فهرس `IX_RefreshTokens_UserId_RevokedAtUtc` على (UserId, RevokedAtUtc)

### `identity.RoleClaims`

صلاحية ممنوحة لدور. مع حقول التدقيق لتسجيل كل تغيير في الصلاحيات (FR-37). — عدد السطور الحالي: 135

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | int | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `RoleId` | uniqueidentifier | لا | FK → identity.Roles | الدور المرتبط. |
| `ClaimType` | nvarchar(max) | نعم |  | نوع المطالبة (مثل permission). |
| `ClaimValue` | nvarchar(max) | نعم |  | قيمة المطالبة (مثل اسم الصلاحية). |

- فهرس `IX_RoleClaims_RoleId` على (RoleId)

### `identity.Roles`

الدور الوظيفي. صلاحياته تُخزَّن كـ Claims من نوع «perm» في جدول RoleClaims. — عدد السطور الحالي: 8

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `ArabicName` | nvarchar(100) | لا |  | اسم الدور بالعربية كما يظهر في الواجهة. |
| `IsSystem` | bit | لا |  | الأدوار الثمانية الأساسية من الوثيقة لا تُحذف (يمكن تعديل صلاحياتها فقط). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `Name` | nvarchar(256) | نعم |  | الاسم الظاهر للمستخدمين. |
| `NormalizedName` | nvarchar(256) | نعم |  | اسم الدور بحروف كبيرة موحدة للبحث الفريد. |
| `ConcurrencyStamp` | nvarchar(max) | نعم |  | ختم التزامن لمنع تعارض التعديلات المتزامنة. |

- فهرس فريد `RoleNameIndex` على (NormalizedName) حيث `([NormalizedName] IS NOT NULL)`

### `identity.SignInEvents`

محاولة دخول واحدة بنتيجتها (UC-01، القرار D1.1): بأي اسم، ولأي حساب إن وُجد، ومن أي عنوان وجهاز، ومتى. للإضافة فقط: لا تُعدَّل بعد كتابتها، وتمر آلياً بسجل التدقيق (Ledger)، ولا تُحذف إلا بعد مدة الاحتفاظ. لا تُكتب فيها كلمة المرور ولا جزء منها أبداً. — عدد السطور الحالي: 28

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | نعم |  | شركة الحساب الذي طابقه الاسم؛ فارغ إن لم يوجد حساب بالاسم. |
| `UserId` | uniqueidentifier | نعم |  | الحساب الذي طابقه الاسم؛ فارغ إن لم يوجد. |
| `UserName` | nvarchar(256) | لا |  | اسم المستخدم كما أدخله صاحب المحاولة، ولو لم يطابق حساباً. |
| `Outcome` | nvarchar(30) | لا |  | نتيجة المحاولة، إحدى قيم SignInOutcome. القيم المسموحة: Succeeded = دخل وصدرت له جلسة.، InvalidPassword = كلمة المرور خاطئة لحساب موجود.، UnknownUser = لا حساب بهذا الاسم؛ والرد له مطابق لكلمة المرور الخاطئة فلا…، LockedOut = الحساب مقفل لتكرار المحاولات الفاشلة، أو أقفلته هذه المحاولة…، AccountDisabled = كلمة المرور صحيحة والحساب موقوف.، DeviceBlocked = الجهاز محظور.، DevicePendingApproval = جهاز جديد أو غير معتمد والسياسة تشترط اعتماده.. |
| `IpAddress` | nvarchar(64) | نعم |  | عنوان IP الذي جاءت منه المحاولة. |
| `DeviceId` | nvarchar(100) | لا |  | معرّف الجهاز الذي أرسله التطبيق. |
| `Platform` | nvarchar(20) | لا |  | منصة المحاولة: web أو android أو ios. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت المحاولة (UTC)، يملؤه النظام آلياً عند الحفظ. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |

- قيد `CK_SignInEvents_AccountMatchesOutcome`: `([Outcome]=N'UnknownUser' AND [UserId] IS NULL AND [CompanyId] IS NULL OR [Outcome]<>N'UnknownUser' AND [UserId] IS NOT NULL)`
- قيد `CK_SignInEvents_Outcome`: `([Outcome]=N'DevicePendingApproval' OR [Outcome]=N'DeviceBlocked' OR [Outcome]=N'AccountDisabled' OR [Outcome]=N'LockedOut' OR [Outcome]=N'UnknownUser' OR [Outcome]=N'InvalidPassword' OR [Outcome]=N'Succeeded')`
- فهرس `IX_SignInEvents_CreatedAtUtc` على (CreatedAtUtc)
- فهرس `IX_SignInEvents_UserId_CreatedAtUtc` على (UserId, CreatedAtUtc)

### `identity.TeamChanges`

سجل تغيّر فريق مستخدم: من نقل المندوب أو كلّف المشرف، ومتى، ومن أي فريق إلى أيّ فريق. يُضاف ولا يُعدَّل (أثر تدقيقي)، ويرفع حدث التكامل الذي تلحق به بقية الوحدات عبر الـ Outbox في معاملة الحفظ نفسها، فلا يضيع التغيير ولا يُطبَّق نصفه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `UserId` | uniqueidentifier | لا |  | المستخدم المرتبط بالسجل. |
| `UserName` | nvarchar(150) | لا |  | اسم الدخول للمستخدم. |
| `Kind` | nvarchar(20) | لا |  | StaffingKinds: مندوب أو مشرف. |
| `FromTeamId` | uniqueidentifier | نعم |  | الفريق السابق (فارغ إن لم يكن في فريق). |
| `ToTeamId` | uniqueidentifier | نعم |  | الفريق الجديد (فارغ عند الإخراج من الفريق). |
| `ChangedById` | uniqueidentifier | لا |  | المستخدم الذي نفّذ النقل. |
| `ChangedByName` | nvarchar(150) | لا |  | اسم من نفّذ النقل. |
| `Reason` | nvarchar(300) | نعم |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `AtUtc` | datetime2(7) | لا |  | وقت الحدث (UTC). |

- فهرس `IX_TeamChanges_BranchId_AtUtc` على (BranchId, AtUtc)
- فهرس `IX_TeamChanges_UserId` على (UserId)

### `identity.UserClaims`

مطالبات (Claims) إضافية مخصصة لمستخدم بعينه (من ASP.NET Identity). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | int | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `UserId` | uniqueidentifier | لا | FK → identity.Users | المستخدم المرتبط بالسجل. |
| `ClaimType` | nvarchar(max) | نعم |  | نوع المطالبة (مثل permission). |
| `ClaimValue` | nvarchar(max) | نعم |  | قيمة المطالبة (مثل اسم الصلاحية). |

- فهرس `IX_UserClaims_UserId` على (UserId)

### `identity.UserDevices`

جهاز مسجّل للمستخدم (FR-34: «التحقق من حالة الحساب والجهاز المسجل»). يُسجَّل تلقائياً عند أول دخول. يمكن للمسؤول حظره (مثلاً عند فقدان الهاتف)، فيُرفض أي دخول أو تجديد منه فوراً. وتسمح سياسة قابلة للتهيئة باشتراط اعتماد جهاز المندوب قبل استخدامه. — عدد السطور الحالي: 7

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `UserId` | uniqueidentifier | لا | FK → identity.Users | المستخدم المرتبط بالسجل. |
| `DeviceId` | nvarchar(100) | لا |  | معرّف ثابت يولّده التطبيق عند تثبيته ويحفظه في التخزين الآمن للهاتف. |
| `DeviceName` | nvarchar(150) | نعم |  | اسم الجهاز كما أبلغ عنه التطبيق. |
| `Platform` | nvarchar(20) | لا |  | web / android / ios. |
| `IsApproved` | bit | لا |  | هل اعتمد المسؤول الجهاز؟ |
| `IsBlocked` | bit | لا |  | جهاز محظور: يُرفض الدخول منه. |
| `FirstSeenUtc` | datetime2(7) | لا |  | أول دخول من الجهاز (UTC). |
| `LastSeenUtc` | datetime2(7) | لا |  | آخر دخول من الجهاز (UTC). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |

- فهرس فريد `IX_UserDevices_UserId_DeviceId` على (UserId, DeviceId)

### `identity.UserLogins`

حسابات دخول خارجية مرتبطة بالمستخدم (من ASP.NET Identity، غير مستخدمة حالياً). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `LoginProvider` | nvarchar(450) | لا | PK | مزوّد الدخول الخارجي. |
| `ProviderKey` | nvarchar(450) | لا | PK | معرّف المستخدم لدى المزوّد الخارجي. |
| `ProviderDisplayName` | nvarchar(max) | نعم |  | اسم المزوّد الظاهر. |
| `UserId` | uniqueidentifier | لا | FK → identity.Users | المستخدم المرتبط بالسجل. |

- فهرس `IX_UserLogins_UserId` على (UserId)

### `identity.UserRoles`

ربط المستخدم بالدور. نرث النوع القياسي لنضيف حقول التدقيق، فيظهر في سجل التدقيق كل منح أو سحب لدور (عملية حساسة). ويتبع المستخدم والدور معاً، فجذره في السجل المستخدم: يُسأل عنه مع أدوار المستخدم، وتُسأل صلاحيات الدور في سجل الدور. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `UserId` | uniqueidentifier | لا | PK | المستخدم المرتبط بالسجل. |
| `RoleId` | uniqueidentifier | لا | PK | الدور المرتبط. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |

- فهرس `IX_UserRoles_RoleId` على (RoleId)

### `identity.Users`

مستخدم النظام. يرث من IdentityUser فيحصل على: تجزئة كلمة المرور، قفل الحساب بعد المحاولات الفاشلة، وبصمة الأمان (SecurityStamp) التي تتغير عند أي تغيير أمني فتُبطل التوكنات القديمة. ونضيف عليه: الاسم، الحالة، ونطاق البيانات (FR-36) المرتبط بالمستخدم لا بالدور. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `FullName` | nvarchar(150) | لا |  | الاسم الكامل للمستخدم. |
| `IsActive` | bit | لا |  | الحساب الموقوف لا يستطيع الدخول ولا تجديد توكنه (FR-34: التحقق من حالة الحساب). |
| `ScopeLevel` | int | لا |  | مستوى النطاق (يُخزَّن كرقم من ScopeLevel في طبقة التطبيق). |
| `CompanyId` | uniqueidentifier | نعم |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | نعم |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `WarehouseId` | uniqueidentifier | نعم |  | المستودع المرتبط بالسجل. |
| `MustChangePassword` | bit | لا |  | إجبار المستخدم على تغيير كلمة المرور في أول دخول (للحسابات التي ينشئها المسؤول). |
| `LastLoginAtUtc` | datetime2(7) | نعم |  | وقت آخر دخول ناجح (UTC). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `UserName` | nvarchar(256) | نعم |  | اسم الدخول للمستخدم. |
| `NormalizedUserName` | nvarchar(256) | نعم |  | اسم الدخول بحروف كبيرة موحدة للبحث الفريد دون اعتبار حالة الأحرف. |
| `Email` | nvarchar(256) | نعم |  | البريد الإلكتروني. |
| `NormalizedEmail` | nvarchar(256) | نعم |  | البريد بحروف كبيرة موحدة للبحث. |
| `EmailConfirmed` | bit | لا |  | هل أُكّد البريد الإلكتروني؟ |
| `PasswordHash` | nvarchar(max) | نعم |  | تجزئة كلمة المرور (PBKDF2 بملح عشوائي)؛ كلمة المرور نفسها لا تُخزَّن أبداً. |
| `SecurityStamp` | nvarchar(max) | نعم |  | ختم أمني يتغير عند تغيير كلمة المرور أو الصلاحيات فيُبطل الجلسات القديمة. |
| `ConcurrencyStamp` | nvarchar(max) | نعم |  | ختم التزامن لمنع تعارض التعديلات المتزامنة. |
| `PhoneNumber` | nvarchar(max) | نعم |  | رقم الهاتف. |
| `PhoneNumberConfirmed` | bit | لا |  | هل أُكّد رقم الهاتف؟ |
| `TwoFactorEnabled` | bit | لا |  | هل المصادقة الثنائية مفعّلة؟ |
| `LockoutEnd` | datetimeoffset(7) | نعم |  | نهاية قفل الحساب بعد محاولات دخول فاشلة متتالية؛ فارغ يعني غير مقفل. |
| `LockoutEnabled` | bit | لا |  | هل يخضع الحساب للقفل بعد المحاولات الفاشلة؟ |
| `AccessFailedCount` | int | لا |  | عدد محاولات الدخول الفاشلة المتتالية منذ آخر دخول ناجح. |

- فهرس `EmailIndex` على (NormalizedEmail)
- فهرس `IX_Users_CompanyId` على (CompanyId)
- فهرس `IX_Users_TeamId` على (TeamId)
- فهرس فريد `UserNameIndex` على (NormalizedUserName) حيث `([NormalizedUserName] IS NOT NULL)`

### `identity.UserTokens`

رموز خاصة بالمستخدم تحفظها ASP.NET Identity (مثل مفاتيح المصادقة الثنائية). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `UserId` | uniqueidentifier | لا | PK | المستخدم المرتبط بالسجل. |
| `LoginProvider` | nvarchar(450) | لا | PK | مزوّد الدخول الخارجي. |
| `Name` | nvarchar(450) | لا | PK | الاسم الظاهر للمستخدمين. |
| `Value` | nvarchar(max) | نعم |  | القيمة. |

### `identity.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 5

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `identity.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-gov"></a>

## `gov`

الحوكمة: سلاسل الاعتماد، وسجل التدقيق (Ledger للإضافة فقط)، والأرشيف المركزي بنسخه، وترقيم المستندات، وسياسات النظام.

```mermaid
erDiagram
    ApprovalRequests ||--o{ ApprovalRequestParties : "RequestId"
    ApprovalRequests ||--o{ ApprovalSteps : "RequestId"
    ArchiveRecords ||--o{ ArchiveAttachments : "RecordId"
    ArchiveRecords ||--o{ ArchiveEditRequests : "RecordId"
    ArchiveRecords ||--o{ ArchiveVersions : "RecordId"
```

### `gov.ApprovalRequestParties`

طرف في الواقعة التي يُطلب اعتمادها (D5.8، BR-02): المنشئ ومن سمّاه المستند معه (المرسل والمستلم في فرق الاستلام). لا يقرر الطرف في الطلب، ولا يظهر له «بانتظار قراري»، ولا يُشعَر بانتظاره. — عدد السطور الحالي: 7

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `RequestId` | uniqueidentifier | لا | PK | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول gov.ApprovalRequests. |
| `UserId` | uniqueidentifier | لا | PK | المستخدم المرتبط بالسجل. |

- فهرس `IX_ApprovalRequestParties_UserId` على (UserId)

### `gov.ApprovalRequests`

طلب الاعتماد (FR-38): يمر بالمستويات تصاعدياً حتى يبلغ المستوى المطلوب، أو يُرفض/يُعاد في أي مستوى. - لا يقرر المنشئ في طلبه (BR-02)، ولا يقرر إلا من مستواه ≥ المستوى الحالي. - قرار من مستوى أعلى يكفي عمّا دونه (مدير المبيعات يعتمد طلب مستوى المشرف مباشرة). - إن لم يُتخذ قرار قبل المهلة يُصعَّد آلياً للمستوى الأعلى، ويُسجَّل كل ذلك في سجل خطوات لا يُعدَّل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(30) | لا |  | النوع. |
| `SourceId` | uniqueidentifier | لا |  | معرّف المستند المصدر (فاتورة، مرتجع، طلبية...) الذي نشأ عنه السجل. |
| `Title` | nvarchar(200) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Reference` | nvarchar(60) | نعم |  | مرجع خارجي اختياري (رقم حوالة أو شيك أو مستند مرتبط). |
| `Reason` | nvarchar(500) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `Amount` | decimal(18,4) | لا |  | المبلغ الذي تحدد به درجة الاعتماد (تجاوز الحد، قيمة الخصم، الفرق، قيمة المصروف...). |
| `DocumentValue` | decimal(18,4) | لا |  | قيمة المستند كاملاً (للعرض). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RequestedById` | uniqueidentifier | لا |  | المستخدم الذي قدّم الطلب. |
| `RequestedByName` | nvarchar(200) | لا |  | اسم مقدم الطلب (نسخة للعرض). |
| `RequestedAtUtc` | datetime2(7) | لا |  | وقت تقديم الطلب (UTC). |
| `RequiredLevel` | int | لا |  | المستوى الإداري المطلوب لاعتماد الطلب (1 مشرف حتى 4 إدارة عليا). |
| `CurrentLevel` | int | لا |  | المستوى الذي ينتظر قراره الطلب الآن. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Pending، Approved، Rejected، Returned، Cancelled. |
| `DueAtUtc` | datetime2(7) | لا |  | مهلة القرار في المستوى الحالي؛ بعدها يُصعَّد آلياً. |
| `EscalationCount` | int | لا |  | عدد مرات تصعيد الطلب لتجاوزه مهلة القرار. |
| `DecidedAtUtc` | datetime2(7) | نعم |  | وقت اتخاذ القرار بالاعتماد أو الرفض (UTC). |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `ExecutedAtUtc` | datetime2(7) | نعم |  | وقت معرفة نتيجة التنفيذ، نُفِّذ أو تعذّر. |
| `Execution` | nvarchar(20) | لا |  | حالة تنفيذ أثر القرار النهائي في الوحدة صاحبة المستند. القيم المسموحة: None، Pending، Executed، Failed. |
| `ExecutionError` | nvarchar(500) | نعم |  | سبب تعذّر التنفيذ كما بلّغت به الوحدة (نقص مخزون، مستند أُلغي...). |

- قيد `CK_ApprovalRequests_Execution`: `([Execution]=N'Failed' OR [Execution]=N'Executed' OR [Execution]=N'Pending' OR [Execution]=N'None')`
- قيد `CK_ApprovalRequests_ExecutionErrorWhenFailed`: `([Execution]=N'Failed' AND [ExecutionError] IS NOT NULL OR [Execution]<>N'Failed' AND [ExecutionError] IS NULL)`
- قيد `CK_ApprovalRequests_ExecutionFollowsDecision`: `([Execution]=N'None' AND ([Status]=N'Cancelled' OR [Status]=N'Pending') OR [Execution]<>N'None' AND ([Status]=N'Returned' OR [Status]=N'Rejected' OR [Status]=N'Approved'))`
- قيد `CK_ApprovalRequests_Levels`: `([CurrentLevel]>=(1) AND [CurrentLevel]<=(3) AND ([RequiredLevel]>=(1) AND [RequiredLevel]<=(3)))`
- قيد `CK_ApprovalRequests_Status`: `([Status]=N'Cancelled' OR [Status]=N'Returned' OR [Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Pending')`
- فهرس `IX_ApprovalRequests_CompanyId_DecidedAtUtc` على (CompanyId, DecidedAtUtc)
- فهرس `IX_ApprovalRequests_CompanyId_Status_DueAtUtc` على (CompanyId, Status, DueAtUtc)
- فهرس `IX_ApprovalRequests_Type_SourceId` على (Type, SourceId)

### `gov.ApprovalSteps`

خطوة في سجل الطلب (تقديم، اعتماد، رفض، إعادة، تصعيد، إلغاء، تنفيذ الأثر أو تعذّره) — إضافة فقط. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RequestId` | uniqueidentifier | لا | FK → gov.ApprovalRequests | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول gov.ApprovalRequests. |
| `Action` | nvarchar(20) | لا |  | الإجراء المنفّذ. القيم المسموحة: Submitted، Approved، Rejected، Returned، Escalated، Cancelled، Executed = نُفِّذ أثر القرار في الوحدة صاحبة المستند.، ExecutionFailed = تعذّر تنفيذ أثر القرار، والسبب في ملاحظة الخطوة.. |
| `Level` | int | لا |  | المستوى الإداري للخطوة. |
| `ActorId` | uniqueidentifier | نعم |  | المستخدم صاحب الخطوة (فارغ للتصعيد الآلي). |
| `ActorName` | nvarchar(200) | لا |  | اسم صاحب الخطوة. |
| `Note` | nvarchar(500) | نعم |  | ملاحظة الخطوة. |
| `AtUtc` | datetime2(7) | لا |  | وقت الحدث (UTC). |

- قيد `CK_ApprovalSteps_Action`: `([Action]=N'ExecutionFailed' OR [Action]=N'Executed' OR [Action]=N'Cancelled' OR [Action]=N'Escalated' OR [Action]=N'Returned' OR [Action]=N'Rejected' OR [Action]=N'Approved' OR [Action]=N'Submitted')`
- فهرس `IX_ApprovalSteps_RequestId` على (RequestId)

### `gov.ArchiveAttachments`

ملف مرفق. المحتوى في مخزن الملفات، وهنا بياناته وبصمته (SHA-256) لكشف أي تلاعب بالملف. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RecordId` | uniqueidentifier | لا | FK → gov.ArchiveRecords | المستند المؤرشف الذي يتبعه السجل. |
| `FileName` | nvarchar(200) | لا |  | اسم الملف الأصلي. |
| `ContentType` | nvarchar(100) | لا |  | نوع المحتوى (MIME). |
| `SizeBytes` | bigint | لا |  | حجم الملف بالبايت. |
| `StorageKey` | nvarchar(300) | لا |  | مفتاح الملف في التخزين (خارج القاعدة). |
| `Sha256` | nvarchar(64) | لا |  | بصمة SHA-256 للملف لكشف أي تلاعب بمحتواه. |
| `UploadedBy` | uniqueidentifier | لا |  | المستخدم الذي رفع الملف. |
| `UploadedByName` | nvarchar(150) | لا |  | اسم من رفع الملف. |
| `UploadedAtUtc` | datetime2(7) | لا |  | وقت الرفع (UTC). |
| `AddedInVersion` | int | لا |  | رقم نسخة المستند التي أُضيف فيها المرفق. |

- فهرس `IX_ArchiveAttachments_RecordId` على (RecordId)

### `gov.ArchiveEditRequests`

طلب تعديل سجل مقفل: المسار الوحيد لتغييره لغير المدير العام. BR-02: لا يراجع المستخدم طلباً قدّمه بنفسه، فيبقى كل تعديل بموافقة شخصين. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RecordId` | uniqueidentifier | لا | FK → gov.ArchiveRecords | المستند المؤرشف الذي يتبعه السجل. |
| `RecordTitle` | nvarchar(200) | لا |  | عنوان المستند وقت الطلب (نسخة للعرض). |
| `RequestedBy` | uniqueidentifier | لا |  | المستخدم الذي طلب التعديل. |
| `RequestedByName` | nvarchar(150) | لا |  | اسم مقدم الطلب (نسخة للعرض). |
| `RequestedAtUtc` | datetime2(7) | لا |  | وقت تقديم الطلب (UTC). |
| `Reason` | nvarchar(500) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `ProposedChange` | nvarchar(1000) | لا |  | التعديل المقترح بصيغة JSON. |
| `ProposedTitle` | nvarchar(200) | نعم |  | عنوان جديد مقترح (اختياري)؛ يُطبَّق عند الاعتماد. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Pending، Approved، Rejected. |
| `ReviewedBy` | uniqueidentifier | نعم |  | المستخدم الذي راجع الطلب. |
| `ReviewedByName` | nvarchar(150) | نعم |  | اسم المراجع (نسخة للعرض). |
| `ReviewedAtUtc` | datetime2(7) | نعم |  | وقت المراجعة (UTC). |
| `ReviewNote` | nvarchar(500) | نعم |  | ملاحظة المراجع عند القبول أو الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_ArchiveEditRequests_Status`: `([Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Pending')`
- فهرس `IX_ArchiveEditRequests_RecordId_Status` على (RecordId, Status)

### `gov.ArchiveRecords`

سجل في الأرشيف المؤسسي: الذاكرة الرسمية للشركة (عقود، محاضر تسوية، سندات، تقارير جرد...). قواعد الحوكمة (مستلهمة من النموذج الأولي ومتسقة مع NFR-08 و BR-02): 1) لا يوجد حذف إطلاقاً، لا فعلي ولا منطقي، ولا توجد نقطة API له. 2) كل تغيير يُنشئ «نسخة» جديدة غير قابلة للتعديل، والنسخ السابقة تبقى محفوظة للقراءة. 3) بعد القفل: لا تعديل مباشر، بل طلب تعديل يراجعه شخص آخر (BR-02)، أو تجاوز موثق للمدير العام. 4) كل نسخة تحمل السبب والمنفذ والوقت، فيمكن الإجابة دائماً عن: من غيّر ماذا ومتى ولماذا. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | نعم |  | الفرع صاحب المستند (فارغ = على مستوى الشركة). يحدد من يراه حسب النطاق. |
| `Title` | nvarchar(200) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `DocumentType` | nvarchar(30) | لا |  | نوع المستند المؤرشف. القيم المسموحة: Contract، Invoice، Receipt، InventoryReport، SettlementMinutes، RoutePlan، AssetCustody، DeliveryNote، Other. |
| `ReferenceNumber` | nvarchar(60) | لا |  | رقم المستند الأصلي (مثل رقم الفاتورة أو العقد). |
| `Description` | nvarchar(1000) | نعم |  | وصف تفصيلي اختياري. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Open = مفتوح: يقبل المرفقات، ويمكن اعتماده وقفله.، Locked = مقفل نهائياً (قراءة فقط): التغيير الوحيد عبر طلب تعديل معتمد…. |
| `CurrentVersion` | int | لا |  | رقم النسخة الحالية؛ كل تعديل معتمد ينشئ نسخة جديدة ولا يُحذف القديم. |
| `LastReason` | nvarchar(1500) | نعم |  | سبب آخر تعديل. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_ArchiveRecords_DocumentType`: `([DocumentType]=N'Other' OR [DocumentType]=N'DeliveryNote' OR [DocumentType]=N'AssetCustody' OR [DocumentType]=N'RoutePlan' OR [DocumentType]=N'SettlementMinutes' OR [DocumentType]=N'InventoryReport' OR [DocumentType]=N'Receipt' OR [DocumentType]=N'Invoice' OR [DocumentType]=N'Contract')`
- قيد `CK_ArchiveRecords_Status`: `([Status]=N'Locked' OR [Status]=N'Open')`
- فهرس `IX_ArchiveRecords_CompanyId_BranchId_Status` على (CompanyId, BranchId, Status)
- فهرس `IX_ArchiveRecords_ReferenceNumber` على (ReferenceNumber)

### `gov.ArchiveVersions` (Ledger للإضافة فقط)

نسخة من السجل: لقطة غير قابلة للتعديل. الجدول في القاعدة من نوع Ledger للإضافة فقط، فلا يمكن تعديل أي نسخة أو حذفها حتى من مدير القاعدة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RecordId` | uniqueidentifier | لا | FK → gov.ArchiveRecords | المستند المؤرشف الذي يتبعه السجل. |
| `Version` | int | لا |  | رقم النسخة متسلسلاً من 1. |
| `Title` | nvarchar(200) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Open = مفتوح: يقبل المرفقات، ويمكن اعتماده وقفله.، Locked = مقفل نهائياً (قراءة فقط): التغيير الوحيد عبر طلب تعديل معتمد…. |
| `Reason` | nvarchar(1500) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `ByUserId` | uniqueidentifier | لا |  | المستخدم الذي أنشأ النسخة. |
| `ByName` | nvarchar(150) | لا |  | اسم منشئ النسخة. |
| `AtUtc` | datetime2(7) | لا |  | وقت الحدث (UTC). |
| `IsOverride` | bit | لا |  | نسخة بتجاوز إداري دون مسار طلب التعديل. |
| `ledger_start_transaction_id` (مخفي) | bigint | لا |  | معاملة SQL Server التي أضافت الصف (عمود Ledger مخفي)، يُستخدم للتحقق من عدم العبث. |
| `ledger_start_sequence_number` (مخفي) | bigint | لا |  | ترتيب العملية داخل معاملة الإضافة (عمود Ledger مخفي). |

- قيد `CK_ArchiveVersions_Status`: `([Status]=N'Locked' OR [Status]=N'Open')`
- فهرس فريد `IX_ArchiveVersions_RecordId_Version` على (RecordId, Version)

### `gov.AuditLogs` (Ledger للإضافة فقط)

سطر في سجل التدقيق (FR-37): من فعل ماذا، ومتى، وما القيم قبل التغيير وبعده. يُكتب داخل نفس معاملة التغيير الأصلي، فلا يمكن أن يحدث تغيير بلا أثر في السجل. الجدول في قاعدة البيانات من نوع SQL Server Ledger (للإضافة فقط)، فلا يمكن تعديل أو حذف أي سطر منه حتى من مدير القاعدة، وأي محاولة عبث تُكشف بالتحقق من سلسلة التجزئة. — عدد السطور الحالي: 262

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `TimestampUtc` | datetime2(7) | لا |  | وقت التغيير (UTC). |
| `UserId` | uniqueidentifier | نعم |  | المستخدم المرتبط بالسجل. |
| `UserName` | nvarchar(256) | نعم |  | اسم الدخول للمستخدم. |
| `Action` | nvarchar(20) | لا |  | Insert / Update / Delete / SoftDelete / BulkDelete (AuditActions). |
| `Module` | nvarchar(50) | لا |  | الوحدة صاحبة السجل (schema)، مثل org أو sales. |
| `EntityType` | nvarchar(200) | لا |  | نوع الكيان الذي تغيّر. |
| `EntityId` | nvarchar(100) | لا |  | معرّف السجل الذي تغيّر. |
| `OldValues` | nvarchar(max) | نعم |  | القيم قبل التغيير بصيغة JSON (فارغة عند الإضافة). |
| `NewValues` | nvarchar(max) | نعم |  | القيم بعد التغيير بصيغة JSON (فارغة عند الحذف). |
| `ChangedColumns` | nvarchar(2000) | نعم |  | أسماء الأعمدة التي تغيرت فعلاً، مفصولة بفواصل. |
| `CorrelationId` | nvarchar(100) | نعم |  | معرّف الطلب لربط سطر التدقيق بسجلات الخادم (Logs) لنفس العملية. |
| `IpAddress` | nvarchar(64) | نعم |  | عنوان IP للطلب الذي أحدث التغيير. |
| `ledger_start_transaction_id` (مخفي) | bigint | لا |  | معاملة SQL Server التي أضافت الصف (عمود Ledger مخفي)، يُستخدم للتحقق من عدم العبث. |
| `ledger_start_sequence_number` (مخفي) | bigint | لا |  | ترتيب العملية داخل معاملة الإضافة (عمود Ledger مخفي). |
| `RootEntityId` | nvarchar(100) | نعم |  | معرّف الجذر. |
| `RootEntityType` | nvarchar(200) | نعم |  | نوع الجذر الذي يتبعه السجل (القائمة لسطر سعرها، والدور لصلاحيته)، أو نوعه نفسه إن كان جذراً. به يُسأل السجل «ما الذي تغيّر في هذه القائمة» بأسطرها. فارغ في السطور السابقة لـ F3.12 وفي العمليات الجماعية. |

- فهرس `IX_AuditLogs_EntityType_EntityId` على (EntityType, EntityId)
- فهرس `IX_AuditLogs_RootEntityType_RootEntityId` على (RootEntityType, RootEntityId)
- فهرس `IX_AuditLogs_TimestampUtc` على (TimestampUtc)

### `gov.DocumentSequences`

عدّاد الترقيم الرسمي لكل (نوع مستند، فرع، سنة). يُقرأ ويُزاد بـ SQL مع قفل داخل معاملة حفظ المستند (انظر DocumentNumbering في البنية المشتركة). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `DocumentType` | nvarchar(10) | لا | PK | نوع المستند (INV فاتورة، RCP سند...). |
| `BranchCode` | nvarchar(20) | لا | PK | رمز الفرع. |
| `Year` | int | لا | PK | السنة؛ الترقيم يبدأ من 1 كل سنة. |
| `LastNumber` | bigint | لا |  | آخر رقم صُرف؛ يُزاد ذرّياً داخل القاعدة فلا يتكرر رقم ولا يُفقد. |

- قيد `CK_DocumentSequences_LastNumber`: `([LastNumber]>=(0))`

### `gov.IdempotentRequests`

حجز مفتاح عدم التكرار (NFR-12، F7.1): يُكتب قبل تنفيذ العملية بإيجار، ويُدّعى داخل معاملة العملية نفسها، ثم يُحفظ رده. المفتاح للمستخدم (لا يقرأ أحد رد غيره)، والمسار والبصمة يمنعان استعماله لطلب آخر. يُحذف بعد انتهاء صلاحيته. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `UserId` | uniqueidentifier | لا |  | صاحب المفتاح: لا يُعاد رد محفوظ لمستخدم آخر. |
| `Key` | nvarchar(100) | لا |  | المفتاح كما أرسله العميل في ترويسة Idempotency-Key. |
| `RequestPath` | nvarchar(300) | لا |  | مسار الطلب الأصلي: المفتاح نفسه على عملية أخرى يُرفض ولا يُعاد له رد هذه. |
| `StatusCode` | int | نعم |  | رمز حالة HTTP للرد الأصلي، بعد اكتماله. |
| `ResponseBody` | nvarchar(max) | نعم |  | جسم الرد الأصلي، يُعاد كما هو إن تكرر الطلب بالمفتاح نفسه والبصمة نفسها. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `ExpiresAtUtc` | datetime2(7) | لا |  | نهاية صلاحية الحجز كله: بعدها يُحذف، والمفتاح نفسه يُعامل طلباً جديداً. |
| `CompletedAtUtc` | datetime2(7) | نعم |  | وقت حفظ الرد (UTC). |
| `LeaseExpiresAtUtc` | datetime2(7) | لا |  | نهاية الإيجار (UTC): قبلها يُطلب من المكرر الانتظار، وبعدها يُستأنف التنفيذ (توقف الخادم قبل الالتزام). |
| `LeaseToken` | uniqueidentifier | لا |  | رمز صاحب الإيجار الحالي: من يستولي على حجز منتهي الإيجار يأخذ رمزاً جديداً، فيفشل ادعاء صاحبه القديم. |
| `RequestHash` | char(64) | لا |  | بصمة SHA-256 للطريقة والمسار والجسم بصيغة موحدة: المفتاح نفسه بمحتوى آخر يُرفض. |
| `State` | nvarchar(20) | لا |  | مرحلة الحجز: قيد التنفيذ، أو ملتزم بلا رد محفوظ، أو مكتمل برده. القيم المسموحة: InProgress = حُجز المفتاح والعملية تُنفَّذ الآن بإيجار محدود.، Committed = التزمت العملية وادّعت الحجز في معاملتها، ولم يُحفظ ردها بعد…، Completed = حُفظ الرد، ويُعاد كما هو لكل إعادة بالمفتاح نفسه والبصمة نفس…. |

- قيد `CK_IdempotentRequests_Completed`: `([State]<>'Completed' OR [StatusCode] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL)`
- قيد `CK_IdempotentRequests_State`: `([State]=N'Completed' OR [State]=N'Committed' OR [State]=N'InProgress')`
- فهرس `IX_IdempotentRequests_ExpiresAtUtc` على (ExpiresAtUtc)
- فهرس فريد `IX_IdempotentRequests_UserId_Key` على (UserId, Key)

### `gov.SystemPolicies`

سياسة قابلة للتهيئة (FR-40): قيمة تشغيلية يضبطها المسؤول من الواجهة دون أي تعديل برمجي، مثل مدة الخمول قبل إنهاء الجلسة، أو تكرار التقاط موقع GPS، أو هامش التسامح الجغرافي للزيارة. — عدد السطور الحالي: 22

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Key` | nvarchar(100) | لا |  | المفتاح الفريد للإعداد. |
| `Value` | nvarchar(1000) | لا |  | القيمة. |
| `ValueType` | nvarchar(20) | لا |  | نوع قيمة السياسة. القيم المسموحة: WholeNumber، FractionalNumber، Boolean، Text. |
| `Category` | nvarchar(50) | لا |  | تصنيف للعرض في الواجهة: الأمان، التتبع، الاعتماد، التنبؤ... |
| `Description` | nvarchar(500) | لا |  | وصف تفصيلي اختياري. |
| `MinValue` | decimal(18,4) | نعم |  | حدود منطقية للقيمة الرقمية، تمنع ضبط قيمة تعطّل النظام (مثل تتبع كل ثانية). |
| `MaxValue` | decimal(18,4) | نعم |  | أعلى قيمة مسموحة للسياسة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_SystemPolicies_ValueType`: `([ValueType]=N'Text' OR [ValueType]=N'Boolean' OR [ValueType]=N'FractionalNumber' OR [ValueType]=N'WholeNumber')`
- فهرس فريد `IX_SystemPolicies_Key` على (Key)

### `gov.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 6

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `gov.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-notify"></a>

## `notify`

المراسلات: المحادثات والرسائل والإشعارات وملاحظات الأداء على المناديب.

```mermaid
erDiagram
    Conversations ||--o{ ConversationParticipants : "ConversationId"
    Conversations ||--o{ Messages : "ConversationId"
```

### `notify.ConversationParticipants`

مشارك في محادثة. آخر وقت قراءة يحدد عدد الرسائل غير المقروءة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `ConversationId` | uniqueidentifier | لا | PK | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول notify.Conversations. |
| `UserId` | uniqueidentifier | لا | PK | المستخدم المرتبط بالسجل. |
| `JoinedAtUtc` | datetime2(7) | لا |  | وقت الانضمام للمحادثة (UTC). |
| `LastReadAtUtc` | datetime2(7) | نعم |  | آخر قراءة (UTC)؛ الرسائل بعده غير مقروءة. |

- فهرس `IX_ConversationParticipants_UserId` على (UserId)

### `notify.Conversations`

المحادثة (FR-39: «إشعارات حسب الحدث والنطاق، ومراسلات داخلية، وملاحظات أداء المشرف»). جذر تجميع يضم المشاركين والرسائل: لا تُضاف رسالة إلا عبره، فيُضمن أن المرسل مشارك فعلاً. الرسائل لا تُعدَّل ولا تُحذف بعد إرسالها (سجل اتصال مؤسسي يمكن الرجوع إليه). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Type` | nvarchar(20) | لا |  | النوع. القيم المسموحة: Direct = محادثة ثنائية بين مستخدمَين.، Broadcast = إعلان من مسؤول إلى جمهور (فريق، فرع، الشركة...).. |
| `Subject` | nvarchar(200) | لا |  | موضوع المحادثة أو عنوان الإعلان. |
| `CreatedBy` | uniqueidentifier | لا |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `LastMessageAtUtc` | datetime2(7) | لا |  | وقت آخر رسالة (UTC) لترتيب المحادثات. |
| `Audience` | nvarchar(20) | نعم |  | جمهور الإعلان (فارغ في المحادثة العادية). القيم المسموحة: Team، Branch، Company، Selected. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_Conversations_Audience`: `([Audience]=N'Selected' OR [Audience]=N'Company' OR [Audience]=N'Branch' OR [Audience]=N'Team')`
- قيد `CK_Conversations_Type`: `([Type]=N'Broadcast' OR [Type]=N'Direct')`
- فهرس `IX_Conversations_CompanyId_LastMessageAtUtc` على (CompanyId, LastMessageAtUtc)

### `notify.Messages`

رسالة واحدة. غير قابلة للتعديل بعد الإرسال. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `ConversationId` | uniqueidentifier | لا | FK → notify.Conversations | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول notify.Conversations. |
| `SenderId` | uniqueidentifier | لا |  | المستخدم المرسل. |
| `Body` | nvarchar(4000) | لا |  | نص الرسالة أو الملاحظة. |
| `Priority` | nvarchar(20) | لا |  | أولوية الرسالة. القيم المسموحة: Normal، High، Urgent. |
| `SentAtUtc` | datetime2(7) | لا |  | وقت الإرسال (UTC). |

- قيد `CK_Messages_Priority`: `([Priority]=N'Urgent' OR [Priority]=N'High' OR [Priority]=N'Normal')`
- فهرس `IX_Messages_ConversationId_SentAtUtc` على (ConversationId, SentAtUtc)

### `notify.PerformanceNotes`

ملاحظة أداء من المشرف (أو مدير المبيعات) على مندوب في نطاقه (FR-39 / UC-29): نوعها ومحورها ونصها، ومرجع اختياري لما بُنيت عليه (تقرير، شهر هدف، مستند)، وموعد متابعة. دورتها: مفتوحة ← اطلع عليها المندوب وردّ ← أغلقها المشرف بنتيجة المتابعة. لا تُعدَّل بعد كتابتها ولا تُحذف، فتبقى سجلاً منصفاً للطرفين. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المندوب الحالي (ينتقل معه إن نُقل فيرى مشرفه الجديد سجله). |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `AuthorId` | uniqueidentifier | لا |  | المشرف أو المدير كاتب الملاحظة. |
| `AuthorName` | nvarchar(200) | لا |  | اسم الكاتب. |
| `Kind` | nvarchar(12) | لا |  | نوع السجل. القيم المسموحة: Praise، Coaching، Warning. |
| `Topic` | nvarchar(16) | لا |  | موضوع الملاحظة. القيم المسموحة: Sales، Mix = مزيج المنتجات والأصناف (ومنه ما يكشفه FR-28).، Collection، Visits، Discipline، Profitability، Other. |
| `Body` | nvarchar(2000) | لا |  | نص الرسالة أو الملاحظة. |
| `Reference` | nvarchar(200) | نعم |  | ما بُنيت عليه الملاحظة (مثل «كشف الأهداف 2026-09» أو رقم فاتورة). |
| `FollowUpOn` | date | نعم |  | موعد المتابعة؛ تجاوزه دون إغلاق يظهر في التنبيهات. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `AcknowledgedAtUtc` | datetime2(7) | نعم |  | وقت الاطلاع على التنبيه (UTC)؛ فارغ يعني لم يُطّلع عليه بعد. |
| `RepReply` | nvarchar(1000) | نعم |  | رد المندوب على الملاحظة. |
| `ResolvedAtUtc` | datetime2(7) | نعم |  | وقت إغلاق الملاحظة (UTC). |
| `ResolvedByName` | nvarchar(200) | نعم |  | اسم من أغلقها. |
| `Outcome` | nvarchar(1000) | نعم |  | نتيجة المتابعة عند الإغلاق. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_PerformanceNotes_Kind`: `([Kind]=N'Warning' OR [Kind]=N'Coaching' OR [Kind]=N'Praise')`
- قيد `CK_PerformanceNotes_Topic`: `([Topic]=N'Other' OR [Topic]=N'Profitability' OR [Topic]=N'Discipline' OR [Topic]=N'Visits' OR [Topic]=N'Collection' OR [Topic]=N'Mix' OR [Topic]=N'Sales')`
- فهرس `IX_PerformanceNotes_AuthorId` على (AuthorId)
- فهرس `IX_PerformanceNotes_CompanyId_BranchId_TeamId` على (CompanyId, BranchId, TeamId)
- فهرس `IX_PerformanceNotes_RepId_CreatedAtUtc` على (RepId, CreatedAtUtc)

### `notify.UserNotifications`

إشعار حدث لمستخدم واحد (FR-39): طلب اعتماد ينتظره، قرار على طلبه، تصعيد، فرق إغلاق... يحمل رابط الشاشة المعنية فيفتحها المستخدم بنقرة من الجرس. لا يُعدَّل إلا بتعليمه مقروءاً. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `UserId` | uniqueidentifier | لا |  | المستخدم المرتبط بالسجل. |
| `Kind` | nvarchar(40) | لا |  | نوع السجل. |
| `Title` | nvarchar(200) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Body` | nvarchar(1000) | لا |  | نص الرسالة أو الملاحظة. |
| `Level` | nvarchar(10) | لا |  | Info / Success / Warning / Critical. |
| `Screen` | nvarchar(60) | نعم |  | مفتاح الشاشة التي يفتحها الإشعار عند النقر. |
| `ParamsJson` | nvarchar(500) | نعم |  | معاملات الشاشة بصيغة JSON (مثل معرّف المستند). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `ReadAtUtc` | datetime2(7) | نعم |  | وقت القراءة (UTC)؛ فارغ يعني غير مقروء. |

- فهرس `IX_UserNotifications_UserId_ReadAtUtc_CreatedAtUtc` على (UserId, ReadAtUtc, CreatedAtUtc)

### `notify.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 4

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `notify.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-catalog"></a>

## `catalog`

الأصناف وقوائم الأسعار وقواعد الخصم الكمّي.

```mermaid
erDiagram
    Products |o--o{ DiscountRules : "ProductId"
    PriceLists ||--o{ PriceListLines : "PriceListId"
    Products ||--o{ PriceListLines : "ProductId"
```

### `catalog.DiscountRules`

قاعدة خصم كمي (FR-04): «اشترِ 10 كراتين فأكثر من الألبان تحصل على 3%». يطبّقها محرك التسعير تلقائياً عند البيع (S5). أما الخصم اليدوي الذي يمنحه المندوب فمحكوم بحد صلاحيته في السياسات، وما تجاوزه يحتاج اعتماداً (BR-06). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Name` | nvarchar(120) | لا |  | الاسم الظاهر للمستخدمين. |
| `Target` | nvarchar(20) | لا |  | ما تنطبق عليه القاعدة: كل الأصناف، أو فئة، أو صنف بعينه. القيم المسموحة: AllProducts، Category، Product. |
| `Category` | nvarchar(80) | نعم |  | الفئة (مجموعة الأصناف أو نوع البند). |
| `ProductId` | uniqueidentifier | نعم | FK → catalog.Products | الصنف المرتبط بالسطر. |
| `MinQuantity` | decimal(18,4) | لا |  | أقل كمية (بوحدة البيع) في السطر لتطبيق الخصم. |
| `DiscountPercent` | decimal(18,4) | لا |  | نسبة الخصم المئوية التي تُمنح آلياً عند بلوغ الحد الأدنى للكمية. |
| `ValidFrom` | date | لا |  | بداية سريان السجل (شاملة). |
| `ValidTo` | date | نعم |  | نهاية سريان السجل (شاملة)؛ فارغ يعني مفتوح المدة. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_DiscountRules_DiscountPercent`: `([DiscountPercent]>(0) AND [DiscountPercent]<=(100))`
- قيد `CK_DiscountRules_MinQuantity`: `([MinQuantity]>(0))`
- قيد `CK_DiscountRules_Period`: `([ValidTo] IS NULL OR [ValidTo]>=[ValidFrom])`
- قيد `CK_DiscountRules_Target`: `([Target]=N'Product' OR [Target]=N'Category' OR [Target]=N'AllProducts')`
- فهرس `IX_DiscountRules_CompanyId_IsActive` على (CompanyId, IsActive)
- فهرس `IX_DiscountRules_ProductId` على (ProductId)

### `catalog.PriceListLines`

سعر صنف واحد داخل قائمة أسعار، مع الحد الأدنى المحلي الذي لا يجوز البيع دونه بلا اعتماد. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `PriceListId` | uniqueidentifier | لا | FK → catalog.PriceLists | قائمة الأسعار المطبّقة. |
| `ProductId` | uniqueidentifier | لا | FK → catalog.Products | الصنف المرتبط بالسطر. |
| `Price` | decimal(18,4) | لا |  | سعر البيع للوحدة قبل الخصم والضريبة، من الـ ERP. |
| `MinPrice` | decimal(18,4) | لا |  | أدنى سعر مسموح للوحدة (محلي، D3.1)؛ البيع دونه يحتاج اعتماداً. لا يتجاوز السعر. |

- قيد `CK_PriceListLines_Price`: `([Price]>=(0) AND [MinPrice]>=(0) AND [MinPrice]<=[Price])`
- فهرس فريد `IX_PriceListLines_PriceListId_ProductId` على (PriceListId, ProductId)
- فهرس `IX_PriceListLines_ProductId` على (ProductId)

### `catalog.PriceLists`

قائمة الأسعار (FR-04): نسخة قراءة من مجال المبيعات في الـ ERP بأسعار أصنافها وسريانها وافتراضيتها (ADR-0009). كل عميل يُربط بقائمة، وغير المرتبط يأخذ الافتراضية. الحد الأدنى للسعر وحده محلي يضبطه مدير المبيعات (D3.1): سعر جديد من الـ ERP يبدأ حده بالسعر نفسه، وسعر ينزل تحت الحد يجعل الحد هو السعر ويُنبَّه المدير. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(120) | لا |  | الاسم الظاهر للمستخدمين. |
| `Currency` | nvarchar(3) | لا |  | رمز العملة (ISO 4217) لأسعار القائمة. |
| `ValidFrom` | date | لا |  | بداية سريان السجل (شاملة). |
| `ValidTo` | date | نعم |  | نهاية سريان السجل (شاملة)؛ فارغ يعني مفتوح المدة. |
| `IsDefault` | bit | لا |  | القائمة التي تُطبَّق على العميل غير المرتبط بقائمة. واحدة لكل شركة كما في الـ ERP. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |

- قيد `CK_PriceLists_Period`: `([ValidTo] IS NULL OR [ValidTo]>=[ValidFrom])`
- فهرس فريد `IX_PriceLists_CompanyId_Code` على (CompanyId, Code)
- فهرس فريد `UX_PriceLists_External` على (CompanyId, SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `catalog.ProductCategories`

فئة الأصناف (مشروبات، ألبان، منظفات...): نسخة قراءة من مجال المخزون في الـ ERP (ADR-0009، D4.4). الصنف يحمل رمزها واسمها معاً؛ فالاسم يُعرض ويُجمَّع به في الربحية، والرمز ثابت تُبنى عليه أهداف المزيج. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Code` | nvarchar(30) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(80) | لا |  | الاسم الظاهر للمستخدمين. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- فهرس فريد `IX_ProductCategories_CompanyId_Code` على (CompanyId, Code)
- فهرس فريد `UX_ProductCategories_External` على (CompanyId, SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `catalog.Products`

المنتج (FR-04): نسخة قراءة من مجال المخزون في الـ ERP (ADR-0009). لا يُنشأ ولا يُعدَّل ولا يُوقف في المنصة، ولا يُحذف. تكلفته المعيارية (تكلفة الوحدة في الـ ERP) أساس «تكلفة البضاعة المباعة» في محرك الربحية، وتُثبَّت على سطر الفاتورة لحظة البيع (BR-15)، فتغيّرها لاحقاً لا يغيّر ربحية المبيعات السابقة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Code` | nvarchar(30) | لا |  | رمز الصنف (SKU) في الـ ERP، فريد داخل الشركة. |
| `Name` | nvarchar(200) | لا |  | الاسم الظاهر للمستخدمين. |
| `Barcode` | nvarchar(50) | نعم |  | الباركود المطبوع على العبوة للبحث السريع بالماسح. |
| `Category` | nvarchar(80) | لا |  | اسم الفئة للعرض والتجميع في الربحية؛ يتبع اسمها في الـ ERP. |
| `Brand` | nvarchar(80) | نعم |  | العلامة التجارية للصنف. |
| `Unit` | nvarchar(30) | لا |  | وحدة البيع (كرتون، حبة، علبة...). |
| `PackSize` | int | لا |  | عدد الحبات في وحدة البيع، لتحويل الكميات في الجرد والتحميل. |
| `StandardCost` | decimal(18,4) | لا |  | التكلفة المعيارية لوحدة البيع (تكلفة الوحدة في الـ ERP)، أساس ربحية الصنف. لا يراها المندوب. |
| `TaxRate` | decimal(18,4) | لا |  | نسبة الضريبة المئوية على الصنف. |
| `IsActive` | bit | لا |  | الموقوف في الـ ERP لا يُباع ولا يُحمَّل، ويبقى في المستندات السابقة وتحليلاتها. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `CategoryCode` | nvarchar(30) | نعم |  | رمز الفئة في الـ ERP (ثابت، تُبنى عليه أهداف المزيج). |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `StandardCostChangedAtUtc` | datetime2(7) | نعم |  | متى تغيّرت التكلفة في الـ ERP. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |

- قيد `CK_Products_StandardCost`: `([StandardCost]>=(0))`
- قيد `CK_Products_TaxRate`: `([TaxRate]>=(0) AND [TaxRate]<=(100))`
- فهرس `IX_Products_Barcode` على (Barcode)
- فهرس `IX_Products_CompanyId_Category` على (CompanyId, Category)
- فهرس `IX_Products_CompanyId_CategoryCode` على (CompanyId, CategoryCode)
- فهرس فريد `IX_Products_CompanyId_Code` على (CompanyId, Code)
- فهرس فريد `UX_Products_External` على (CompanyId, SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `catalog.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `catalog.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-crm"></a>

## `crm`

العملاء والموزعون والوكلاء، وإسناد العملاء للمناديب، والعملاء المستهدفون قبل اعتمادهم.

```mermaid
erDiagram
    Customers ||--o{ CustomerAssignments : "CustomerId"
    Partners ||--o{ PartnerIncentiveTiers : "PartnerId"
```

### `crm.CustomerAssignments`

فترة إسناد العميل لمندوب. سجل تاريخي: يُنشأ ثم تُغلق فترته عند التحويل، ولا يُحذف أبداً (BR-04). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CustomerId` | uniqueidentifier | لا | FK → crm.Customers | العميل المرتبط بالسجل. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `ValidFrom` | date | لا |  | بداية سريان السجل (شاملة). |
| `ValidTo` | date | نعم |  | فارغ = الإسناد الحالي. |
| `DebtResponsibility` | nvarchar(20) | نعم |  | قرار مسؤولية الدين عند التحويل (فارغ في أول إسناد). القيم المسموحة: PreviousRep = الديون السابقة تبقى على المندوب السابق حتى تحصيلها، والجديد…، NewRep = ينتقل الرصيد القائم كله إلى مسؤولية المندوب الجديد.. |
| `Reason` | nvarchar(300) | نعم |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `PreviousRepName` | nvarchar(200) | نعم |  | اسم المندوب السابق قبل هذا الإسناد (فارغ في الإسناد الأول). |
| `AssignedById` | uniqueidentifier | لا |  | المستخدم الذي نفّذ الإسناد. |
| `AssignedByName` | nvarchar(200) | لا |  | اسم من نفّذ الإسناد (نسخة للعرض). |
| `AssignedAtUtc` | datetime2(7) | لا |  | وقت تنفيذ الإسناد (UTC). |

- قيد `CK_CustomerAssignments_DebtResponsibility`: `([DebtResponsibility]=N'NewRep' OR [DebtResponsibility]=N'PreviousRep')`
- قيد `CK_CustomerAssignments_Period`: `([ValidTo] IS NULL OR [ValidTo]>=[ValidFrom])`
- فهرس `IX_CustomerAssignments_CustomerId_ValidFrom` على (CustomerId, ValidFrom)
- فهرس `IX_CustomerAssignments_RepId_ValidTo` على (RepId, ValidTo)
- فهرس فريد `UX_CustomerAssignments_Current` على (CustomerId) حيث `([ValidTo] IS NULL)`

### `crm.Customers`

العميل (FR-02): نسخة قراءة من مجال العملاء في الـ ERP (ADR-0009) ببياناته التجارية وحده الائتماني وأجله وقائمة أسعاره وفرعه وحالته، ومعها حقول محلية لا تمسها المزامنة: الموقع ونطاقه، الشريحة والمنطقة، الملاحظات، إيقاف البيع الآجل الميداني (D3.2)، وتاريخ إسناده للمناديب كاملاً (FR-07). الإسناد الحالي منسوخ في حقول Current* لتسريع مرشح نطاق البيانات («عملائي» للمندوب، «عملاء فريقي» للمشرف). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(200) | لا |  | الاسم الظاهر للمستخدمين. |
| `LegalName` | nvarchar(200) | نعم |  | الاسم القانوني في السجل التجاري (للفواتير الضريبية). |
| `Segment` | nvarchar(20) | لا |  | شريحة العميل (حجم التعامل) التي تحدد أولوية زيارته. القيم المسموحة: Retail، Wholesale، Supermarket، HoReCa، Kiosk، Institution. |
| `ContactPerson` | nvarchar(120) | نعم |  | اسم الشخص المسؤول للتواصل. |
| `Phone` | nvarchar(30) | نعم |  | رقم الهاتف. |
| `City` | nvarchar(80) | نعم |  | المدينة. |
| `Address` | nvarchar(300) | نعم |  | العنوان النصي. |
| `Latitude` | decimal(9,6) | نعم |  | خط العرض (درجات عشرية، WGS84). |
| `Longitude` | decimal(9,6) | نعم |  | خط الطول (درجات عشرية، WGS84). |
| `GeofenceMeters` | int | نعم |  | نصف قطر النطاق الجغرافي لقبول الزيارة (BR-11). فارغ = السياسة العامة. |
| `TaxNumber` | nvarchar(50) | نعم |  | الرقم الضريبي للعميل. |
| `CommercialRegister` | nvarchar(50) | نعم |  | رقم السجل التجاري للعميل. |
| `Notes` | nvarchar(1000) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `CreditLimit` | decimal(18,4) | لا |  | الحد الائتماني: لا بيع آجل يتجاوزه دون اعتماد (BR-06). |
| `PaymentTermDays` | int | لا |  | أجل السداد بالأيام (0 = نقدي). |
| `PriceListId` | uniqueidentifier | نعم |  | قائمة أسعار العميل في وحدة Catalog (معرّف فقط، لا مفتاح أجنبي بين الوحدات). فارغ = القائمة الافتراضية. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Active، Suspended. |
| `StatusReason` | nvarchar(300) | نعم |  | سبب الإيقاف (من الـ ERP)؛ فارغ للعميل النشط. |
| `CurrentRepId` | uniqueidentifier | نعم |  | المندوب المسند إليه العميل حالياً؛ نسخة من آخر إسناد لتسريع الاستعلام والنطاق. |
| `CurrentRepName` | nvarchar(200) | نعم |  | اسم المندوب الحالي (نسخة للعرض). |
| `CurrentTeamId` | uniqueidentifier | نعم |  | فريق المندوب الحالي؛ يحدد من يرى العميل من المشرفين. |
| `SourceProspectId` | uniqueidentifier | نعم |  | العميل المستهدف الذي تحوّل إلى هذا العميل (FR-03)، لتتبع مصدره. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `CreditHold` | bit | لا |  | إيقاف البيع الآجل الميداني (D3.2، FR-31): محلي، بقرار مدير المبيعات أو بتوصية معتمدة، فلا يُباع له إلا نقداً حتى يُرفع. أما إيقاف العميل في الـ ERP فيمنع كل بيع (Status). |
| `CreditHoldAtUtc` | datetime2(7) | نعم |  | وقت إيقاف البيع الآجل للعميل (UTC)؛ فارغ يعني الآجل متاح. |
| `CreditHoldReason` | nvarchar(300) | نعم |  | سبب إيقاف البيع الآجل. |
| `ExternalId` | varchar(64) | نعم |  | معرّف السجل في نظام الشركة المصدر؛ فارغ لسجل أُنشئ محلياً قبل ربطه. |
| `SourceModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل للسجل في نظام الشركة (UTC)؛ لا تُطبَّق نسخة أقدم منه. |
| `SourceSystem` | varchar(20) | نعم |  | نظام الشركة المصدر للسجل: hr أو accounting أو inventory أو crm أو sales. |
| `SyncedAtUtc` | datetime2(7) | نعم |  | وقت آخر تغيير طُبِّق من نظام الشركة (UTC). |
| `CustomerSince` | date | نعم |  | تاريخ بدء التعامل مع الشركة (F3.14): به وحده يُعدّ العميل «جديداً». فارغ = غير معروف (عميل التحميل الأول بلا تاريخ موثوق من الـ ERP)، فلا يُعدّ جديداً، ولا يُستبدل بتاريخ وصوله أو مزامنته أبداً: تلك حقول تقنية لا تدخل مؤشراً. |
| `Origin` | nvarchar(20) | لا |  | من أين جاء السجل: المنصة، أو الـ ERP بعد التحميل الأول، أو التحميل الأول. لا يتغير بعد إنشائه. القيم المسموحة: Platform = فُتح في المنصة من مستهدف معتمد. بدأ التعامل يوم اعتماده.، ErpIncremental = فتحته الشركة في الـ ERP بعد التحميل الأول.، BulkLoad = كان عميلاً قبل وصول المنصة إلى الـ ERP.. |

- قيد `CK_Customers_Coordinates`: `(([Latitude] IS NULL OR [Latitude]>=(-90) AND [Latitude]<=(90)) AND ([Longitude] IS NULL OR [Longitude]>=(-180) AND [Longitude]<=(180)))`
- قيد `CK_Customers_CreditLimit`: `([CreditLimit]>=(0))`
- قيد `CK_Customers_GeofenceMeters`: `([GeofenceMeters]>(0))`
- قيد `CK_Customers_Origin`: `([Origin]=N'BulkLoad' OR [Origin]=N'ErpIncremental' OR [Origin]=N'Platform')`
- قيد `CK_Customers_PaymentTermDays`: `([PaymentTermDays]>=(0))`
- قيد `CK_Customers_Segment`: `([Segment]=N'Institution' OR [Segment]=N'Kiosk' OR [Segment]=N'HoReCa' OR [Segment]=N'Supermarket' OR [Segment]=N'Wholesale' OR [Segment]=N'Retail')`
- قيد `CK_Customers_Status`: `([Status]=N'Suspended' OR [Status]=N'Active')`
- فهرس `IX_Customers_CompanyId_BranchId_Status` على (CompanyId, BranchId, Status)
- فهرس فريد `IX_Customers_CompanyId_Code` على (CompanyId, Code)
- فهرس `IX_Customers_CurrentRepId` على (CurrentRepId)
- فهرس `IX_Customers_CurrentTeamId` على (CurrentTeamId)
- فهرس فريد `UX_Customers_External` على (CompanyId, SourceSystem, ExternalId) حيث `([ExternalId] IS NOT NULL)`

### `crm.PartnerIncentiveTiers`

شريحة حافز كمّي في عقد الشريك: كلما بلغت مسحوبات الشهر حدها استحق نسبة حافز أعلى. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `PartnerId` | uniqueidentifier | لا | FK → crm.Partners | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `MinQuantity` | decimal(18,4) | لا |  | الحد الأدنى لكمية مسحوبات الشهر لبلوغ الشريحة. |
| `BonusPercent` | decimal(18,4) | لا |  | نسبة الحافز المئوية من صافي مسحوبات الشهر عند بلوغ الشريحة. |

- قيد `CK_PartnerIncentiveTiers_Tier`: `([MinQuantity]>(0) AND [BonusPercent]>(0) AND [BonusPercent]<=(100))`
- فهرس `IX_PartnerIncentiveTiers_PartnerId` على (PartnerId)

### `crm.Partners`

الموزع أو الوكيل (FR-05): منطقته وشروطه التجارية — نسبة الخصم التجاري، وشرائح الحوافز الكمية، وآجال السداد. وهو «مركز ربحية» مستقل يُحتسب صافي ربحه مثل المندوب (FR-26). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(200) | لا |  | الاسم الظاهر للمستخدمين. |
| `Kind` | nvarchar(20) | لا |  | نوع السجل. القيم المسموحة: Distributor، Agent. |
| `ContactPerson` | nvarchar(120) | نعم |  | اسم الشخص المسؤول للتواصل. |
| `Phone` | nvarchar(30) | نعم |  | رقم الهاتف. |
| `City` | nvarchar(80) | نعم |  | المدينة. |
| `Address` | nvarchar(300) | نعم |  | العنوان النصي. |
| `TradeDiscountPercent` | decimal(18,4) | لا |  | نسبة الخصم التجاري الثابت في عقد الشريك، تُخصم من كل طلبية. |
| `PaymentTermDays` | int | لا |  | أجل السداد بالأيام من تاريخ الطلبية. |
| `CreditLimit` | decimal(18,4) | لا |  | الحد الائتماني: أقصى رصيد مفتوح مسموح؛ صفر يعني بلا حد. |
| `ContractStart` | date | لا |  | بداية سريان عقد الشريك. |
| `ContractEnd` | date | نعم |  | نهاية العقد؛ فارغ يعني مفتوح المدة. |
| `Notes` | nvarchar(1000) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `CreditHold` | bit | لا |  | تجميد البيع الآجل (FR-31): يُفرض بتوصية معتمدة، فتمر كل طلبياته بالاعتماد حتى يُرفع. |
| `CreditHoldAtUtc` | datetime2(7) | نعم |  | وقت إيقاف البيع الآجل للشريك (UTC). |
| `CreditHoldReason` | nvarchar(300) | نعم |  | سبب إيقاف البيع الآجل للشريك. |

- قيد `CK_Partners_Contract`: `([ContractEnd] IS NULL OR [ContractEnd]>=[ContractStart])`
- قيد `CK_Partners_CreditLimit`: `([CreditLimit]>=(0))`
- قيد `CK_Partners_Kind`: `([Kind]=N'Agent' OR [Kind]=N'Distributor')`
- قيد `CK_Partners_PaymentTermDays`: `([PaymentTermDays]>=(0))`
- قيد `CK_Partners_TradeDiscountPercent`: `([TradeDiscountPercent]>=(0) AND [TradeDiscountPercent]<=(100))`
- فهرس فريد `IX_Partners_CompanyId_Code` على (CompanyId, Code)

### `crm.TargetCustomers`

العميل المستهدف (FR-03): يرفعه المندوب من الميدان، فيراجعه مشرف أو مدير آخر (BR-02) فيحوّله إلى عميل نشط أو يرفضه بسبب. لا يُحذف بعد المراجعة: يبقى سجلاً لنشاط المندوب في استقطاب العملاء. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `Name` | nvarchar(200) | لا |  | الاسم الظاهر للمستخدمين. |
| `Segment` | nvarchar(20) | لا |  | الشريحة المقترحة للعميل المستهدف. القيم المسموحة: Retail، Wholesale، Supermarket، HoReCa، Kiosk، Institution. |
| `ContactPerson` | nvarchar(120) | نعم |  | اسم الشخص المسؤول للتواصل. |
| `Phone` | nvarchar(30) | نعم |  | رقم الهاتف. |
| `City` | nvarchar(80) | نعم |  | المدينة. |
| `Address` | nvarchar(300) | نعم |  | العنوان النصي. |
| `Latitude` | decimal(9,6) | نعم |  | خط العرض (درجات عشرية، WGS84). |
| `Longitude` | decimal(9,6) | نعم |  | خط الطول (درجات عشرية، WGS84). |
| `EstimatedMonthlyPurchases` | decimal(18,4) | نعم |  | تقدير المندوب لمشتريات العميل الشهرية، يساعد المراجع على تقدير الحد الائتماني. |
| `Notes` | nvarchar(1000) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `SubmittedById` | uniqueidentifier | لا |  | المندوب الذي اقترح العميل المستهدف. |
| `SubmittedByName` | nvarchar(200) | لا |  | اسم المندوب المقترح (نسخة للعرض). |
| `SubmittedByTeamId` | uniqueidentifier | نعم |  | فريق المندوب المقترح؛ يحدد المشرف الذي يراجع الطلب. |
| `SubmittedAtUtc` | datetime2(7) | لا |  | وقت الرفع للمراجعة (UTC). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Pending، Approved، Rejected. |
| `ReviewedById` | uniqueidentifier | نعم |  | المستخدم الذي راجع السجل. |
| `ReviewedByName` | nvarchar(200) | نعم |  | اسم المراجع (نسخة للعرض). |
| `ReviewedAtUtc` | datetime2(7) | نعم |  | وقت المراجعة (UTC). |
| `ReviewNote` | nvarchar(500) | نعم |  | ملاحظة المراجع عند القبول أو الرفض. |
| `CustomerId` | uniqueidentifier | نعم |  | العميل الذي نتج عن الاعتماد. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_TargetCustomers_Segment`: `([Segment]=N'Institution' OR [Segment]=N'Kiosk' OR [Segment]=N'HoReCa' OR [Segment]=N'Supermarket' OR [Segment]=N'Wholesale' OR [Segment]=N'Retail')`
- قيد `CK_TargetCustomers_Status`: `([Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Pending')`
- فهرس `IX_TargetCustomers_CompanyId_BranchId_Status` على (CompanyId, BranchId, Status)
- فهرس `IX_TargetCustomers_SubmittedById` على (SubmittedById)

### `crm.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 3

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `crm.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-planning"></a>

## `planning`

التخطيط: خطط السير اليومية بمحطاتها، والأهداف البيعية الشهرية بمزيج فئاتها.

```mermaid
erDiagram
    RoutePlans ||--o{ RoutePlanStops : "RoutePlanId"
    SalesTargets ||--o{ TargetLines : "SalesTargetId"
```

### `planning.RoutePlans`

خطة السير (FR-06): زيارات المندوب لفترة (يوم/أسبوع/شهر) بترتيب كل يوم. يُعدّها المشرف، ويعتمدها مدير المبيعات إن اشترطت السياسة، ثم تُنشر فتظهر للمندوب في تطبيقه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `Title` | nvarchar(150) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Period` | nvarchar(20) | لا |  | مدة الخطة. القيم المسموحة: Daily، Weekly، Monthly. |
| `StartDate` | date | لا |  | أول يوم في الخطة. |
| `EndDate` | date | لا |  | آخر يوم في الخطة. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Draft، PendingApproval، Published، Returned. |
| `PreparedById` | uniqueidentifier | لا |  | المشرف الذي أعدّ الخطة. |
| `PreparedByName` | nvarchar(200) | لا |  | اسم معدّ الخطة. |
| `SubmittedAtUtc` | datetime2(7) | نعم |  | وقت الرفع للمراجعة (UTC). |
| `ReviewedById` | uniqueidentifier | نعم |  | المستخدم الذي راجع السجل. |
| `ReviewedByName` | nvarchar(200) | نعم |  | اسم المراجع (نسخة للعرض). |
| `ReviewedAtUtc` | datetime2(7) | نعم |  | وقت المراجعة (UTC). |
| `ReviewNote` | nvarchar(500) | نعم |  | ملاحظة المراجع عند القبول أو الرفض. |
| `PublishedAtUtc` | datetime2(7) | نعم |  | وقت النشر للمندوب (UTC). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_RoutePlans_Period`: `([EndDate]>=[StartDate])`
- قيد `CK_RoutePlans_Status`: `([Status]=N'Returned' OR [Status]=N'Published' OR [Status]=N'PendingApproval' OR [Status]=N'Draft')`
- فهرس `IX_RoutePlans_CompanyId_BranchId_Status` على (CompanyId, BranchId, Status)
- فهرس `IX_RoutePlans_RepId_StartDate_EndDate` على (RepId, StartDate, EndDate)

### `planning.RoutePlanStops`

محطة في خطة السير: عميل بترتيبه وغرض زيارته ووقتها المخطط. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RoutePlanId` | uniqueidentifier | لا | FK → planning.RoutePlans | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول planning.RoutePlans. |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `Sequence` | int | لا |  | ترتيب المحطة في يومها. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `Purpose` | nvarchar(20) | لا |  | غرض الزيارة. القيم المسموحة: Sales، Collection، Survey، Merchandising. |
| `PlannedTime` | time(7) | نعم |  | الوقت المخطط للوصول (اختياري). |
| `Notes` | nvarchar(300) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `Latitude` | decimal(9,6) | نعم |  | خط العرض (درجات عشرية، WGS84). |
| `Longitude` | decimal(9,6) | نعم |  | خط الطول (درجات عشرية، WGS84). |

- قيد `CK_RoutePlanStops_Purpose`: `([Purpose]=N'Merchandising' OR [Purpose]=N'Survey' OR [Purpose]=N'Collection' OR [Purpose]=N'Sales')`
- فهرس `IX_RoutePlanStops_CustomerId_Date` على (CustomerId, Date)
- فهرس `IX_RoutePlanStops_RoutePlanId_Date_Sequence` على (RoutePlanId, Date, Sequence)

### `planning.SalesTargets`

هدف المندوب الشهري (FR-08) بالقيمة والكمية، مربوط بمزيج المنتجات. الإجمالي هو مجموع أسطر المزيج دائماً، فلا يمكن أن يختلف الهدف الكلي عن تفصيله. ربطه بالمزيج يكشف «التحايل على الهدف» (FR-31): تحقيق القيمة ببيع الأصناف السهلة فقط. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `Month` | date | لا |  | أول يوم في الشهر المستهدف. |
| `AmountTarget` | decimal(18,4) | لا |  | الهدف بالقيمة (صافي المبيعات) للشهر. |
| `QuantityTarget` | decimal(18,4) | لا |  | الهدف بالكمية للشهر. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Draft، Approved. |
| `SetById` | uniqueidentifier | لا |  | من وضع الهدف (المشرف). |
| `SetByName` | nvarchar(200) | لا |  | اسم واضع الهدف. |
| `ApprovedById` | uniqueidentifier | نعم |  | من اعتمد الهدف (مدير المبيعات). |
| `ApprovedByName` | nvarchar(200) | نعم |  | اسم المعتمد. |
| `ApprovedAtUtc` | datetime2(7) | نعم |  | وقت الاعتماد (UTC). |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_SalesTargets_Status`: `([Status]=N'Approved' OR [Status]=N'Draft')`
- قيد `CK_SalesTargets_Targets`: `([AmountTarget]>=(0) AND [QuantityTarget]>=(0))`
- فهرس فريد `IX_SalesTargets_RepId_Month` على (RepId, Month) حيث `([IsDeleted]=(0))`

### `planning.TargetLines`

سطر في مزيج الهدف: فئة بقيمتها وكميتها المستهدفة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `SalesTargetId` | uniqueidentifier | لا | FK → planning.SalesTargets | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول planning.SalesTargets. |
| `Category` | nvarchar(80) | لا |  | الفئة (مجموعة الأصناف أو نوع البند). |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `Quantity` | decimal(18,4) | لا |  | الكمية بوحدة الصنف. |

- قيد `CK_TargetLines_Targets`: `([Amount]>=(0) AND [Quantity]>=(0))`
- فهرس `IX_TargetLines_SalesTargetId` على (SalesTargetId)

### `planning.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `planning.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-field"></a>

## `field`

العمل الميداني: الرحلات ونقاط الموقع والزيارات والتنبيهات والمصروفات والعهد والإغلاق اليومي.

### `field.Alerts`

تنبيه ميداني للمشرف (FR-20، BR-11): زيارة خارج النطاق، موقع محاكى، تأخر عن زيارة مخططة، انحراف عن المسار، قفزة سرعة مستحيلة. يُدفع لحظياً ويبقى في السجل حتى يُطّلع عليه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TripId` | uniqueidentifier | نعم |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `VisitId` | uniqueidentifier | نعم |  | الزيارة التي وقع خلالها السجل. |
| `CustomerId` | uniqueidentifier | نعم |  | العميل المرتبط بالسجل. |
| `Type` | nvarchar(30) | لا |  | النوع. القيم المسموحة: OutsideGeofence، MockLocation، LateVisit، RouteDeviation، ImplausibleSpeed، UnplannedVisit. |
| `Severity` | nvarchar(20) | لا |  | درجة خطورة التنبيه. القيم المسموحة: Info، Warning، Critical. |
| `Message` | nvarchar(500) | لا |  | نص التنبيه كما يظهر للمشرف. |
| `Latitude` | float | نعم |  | خط العرض (درجات عشرية، WGS84). |
| `Longitude` | float | نعم |  | خط الطول (درجات عشرية، WGS84). |
| `OccurredAtUtc` | datetime2(7) | لا |  | وقت وقوع المخالفة (UTC). |
| `AcknowledgedById` | uniqueidentifier | نعم |  | المستخدم الذي اطّلع على التنبيه. |
| `AcknowledgedByName` | nvarchar(200) | نعم |  | اسم من اطّلع على التنبيه. |
| `AcknowledgedAtUtc` | datetime2(7) | نعم |  | وقت الاطلاع على التنبيه (UTC)؛ فارغ يعني لم يُطّلع عليه بعد. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_Alerts_Severity`: `([Severity]=N'Critical' OR [Severity]=N'Warning' OR [Severity]=N'Info')`
- قيد `CK_Alerts_Type`: `([Type]=N'UnplannedVisit' OR [Type]=N'ImplausibleSpeed' OR [Type]=N'RouteDeviation' OR [Type]=N'LateVisit' OR [Type]=N'MockLocation' OR [Type]=N'OutsideGeofence')`
- فهرس `IX_Alerts_CompanyId_OccurredAtUtc` على (CompanyId, OccurredAtUtc)
- فهرس `IX_Alerts_TripId_Type` على (TripId, Type)

### `field.Custodies`

عهدة لدى مندوب: سلفة نقدية أو أصل (جهاز، طابعة...) بدورة طلب ثم اعتماد ثم تسليم ثم تسوية. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `HolderId` | uniqueidentifier | لا |  | صاحب العهدة (المسؤول عنها بعد تسليمها). |
| `HolderName` | nvarchar(200) | لا |  | اسم المندوب حامل العهدة. |
| `Kind` | nvarchar(10) | لا |  | نوع السجل. القيم المسموحة: Cash = سلفة نقدية لمصروفات ميدانية، تُسوّى بإرجاع المتبقي.، Asset = أصل (جهاز، طابعة، ميزان، ثلاجة عرض...) يُسلَّم ويُسترد.. |
| `Title` | nvarchar(150) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Description` | nvarchar(500) | نعم |  | وصف تفصيلي اختياري. |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `RequestedById` | uniqueidentifier | لا |  | المستخدم الذي طلب العهدة. |
| `RequestedByName` | nvarchar(200) | لا |  | اسم مقدم الطلب (نسخة للعرض). |
| `RequestedAtUtc` | datetime2(7) | لا |  | وقت تقديم الطلب (UTC). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: PendingApproval، Approved، Delivered، Settled، Rejected. |
| `ApprovedByName` | nvarchar(200) | نعم |  | اسم من اعتمد العهدة. |
| `ApprovedAtUtc` | datetime2(7) | نعم |  | وقت الاعتماد (UTC). |
| `DeliveredByName` | nvarchar(200) | نعم |  | اسم من سلّم العهدة. |
| `DeliveredAtUtc` | datetime2(7) | نعم |  | وقت التسليم (UTC). |
| `DeliveryKey` | nvarchar(200) | نعم |  | إيصال التسليم الموقّع: مفتاح الملف في مخزن الملفات (الملف نفسه خارج القاعدة). |
| `DeliveryFileName` | nvarchar(200) | نعم |  | إيصال التسليم الموقّع: اسم الملف الأصلي كما رُفع. |
| `DeliveryFileType` | nvarchar(100) | نعم |  | إيصال التسليم الموقّع: نوع محتوى الملف (MIME) مثل image/jpeg أو application/pdf. |
| `SettledByName` | nvarchar(200) | نعم |  | اسم من سوّى العهدة. |
| `SettledAtUtc` | datetime2(7) | نعم |  | وقت التسوية (UTC). |
| `SettledAmount` | decimal(18,4) | نعم |  | للسلفة: المبلغ المعاد نقداً (والفرق = ما صُرف بمستندات). للأصل: القيمة المستردة. |
| `SettlementNote` | nvarchar(500) | نعم |  | ملاحظة التسوية. |
| `SettlementKey` | nvarchar(200) | نعم |  | مستند التسوية: مفتاح الملف في مخزن الملفات (الملف نفسه خارج القاعدة). |
| `SettlementFileName` | nvarchar(200) | نعم |  | مستند التسوية: اسم الملف الأصلي كما رُفع. |
| `SettlementFileType` | nvarchar(100) | نعم |  | مستند التسوية: نوع محتوى الملف (MIME) مثل image/jpeg أو application/pdf. |
| `RejectReason` | nvarchar(500) | نعم |  | سبب رفض الطلب. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Custodies_Kind`: `([Kind]=N'Asset' OR [Kind]=N'Cash')`
- قيد `CK_Custodies_Status`: `([Status]=N'Rejected' OR [Status]=N'Settled' OR [Status]=N'Delivered' OR [Status]=N'Approved' OR [Status]=N'PendingApproval')`
- فهرس فريد `IX_Custodies_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Custodies_HolderId_Status` على (HolderId, Status)

### `field.DailyClosings`

الإغلاق اليومي: المتوقع يحتسبه النظام، والفعلي يعدّه المندوب (بالفئات النقدية)، والفرق يُوثَّق. ضمن التسامح تُقفل الرحلة فوراً؛ وفوقه تتوقف بانتظار اعتماد المشرف، ورفضه يعيدها للمندوب للتصحيح. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TripId` | uniqueidentifier | لا |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `Visits` | int | لا |  | عدد الزيارات المنفذة في اليوم. |
| `PlannedStops` | int | لا |  | عدد محطات خطة السير لليوم. |
| `DistanceKm` | float | لا |  | المسافة المقطوعة بالكيلومتر من نقاط الموقع. |
| `Invoices` | int | لا |  | عدد الفواتير المرحّلة في اليوم. |
| `SalesTotal` | decimal(18,4) | لا |  | إجمالي مبيعات اليوم. |
| `CashSales` | decimal(18,4) | لا |  | المبيعات النقدية. |
| `CreditSales` | decimal(18,4) | لا |  | المبيعات الآجلة. |
| `CashCollected` | decimal(18,4) | لا |  | إجمالي النقد المحصَّل (مبيعات نقدية وسندات قبض نقدية). |
| `OtherCollected` | decimal(18,4) | لا |  | التحصيل بغير النقد (حوالة، شيك). |
| `ReturnsTotal` | decimal(18,4) | لا |  | قيمة المرتجعات في اليوم. |
| `Margin` | decimal(18,4) | لا |  | مجمل ربح مبيعات اليوم (المبيعات − تكلفة البضاعة). |
| `ExpensesTotal` | decimal(18,4) | لا |  | مصروفات اليوم المعتمدة. |
| `ExpectedCash` | decimal(18,4) | لا |  | النقد المتوقع تسليمه = التحصيل النقدي − المصروفات (لا يقل عن صفر). |
| `Reimbursement` | decimal(18,4) | لا |  | مستحق للمندوب: مصروفات دفعها أكثر من تحصيله النقدي. |
| `ActualCash` | decimal(18,4) | لا |  | النقد الذي سلّمه المندوب فعلاً. |
| `CashVariance` | decimal(18,4) | لا |  | الفعلي − المتوقع: سالب = عجز، موجب = زيادة. |
| `Tolerance` | decimal(18,4) | لا |  | الفرق المسموح بين المتوقع والفعلي؛ ما تجاوزه يُرسل للاعتماد. |
| `DenominationsJson` | nvarchar(500) | نعم |  | عدّ الفئات النقدية كما أدخله المندوب (JSON: الفئة ← العدد). |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Closed = الفرق ضمن التسامح أو اعتمده المشرف: أُقفلت الرحلة.، PendingApproval = الفرق فوق التسامح: بانتظار المشرف، والرحلة متوقفة.، Returned = أعاده المشرف للتصحيح (إعادة العد)؛ يقدّم المندوب إغلاقاً جدي…. |
| `SubmittedAtUtc` | datetime2(7) | لا |  | وقت الرفع للمراجعة (UTC). |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_DailyClosings_ActualCash`: `([ActualCash]>=(0) AND [Tolerance]>=(0))`
- قيد `CK_DailyClosings_Status`: `([Status]=N'Returned' OR [Status]=N'PendingApproval' OR [Status]=N'Closed')`
- فهرس `IX_DailyClosings_CompanyId_Date` على (CompanyId, Date)
- فهرس `IX_DailyClosings_TripId` على (TripId)

### `field.Expenses`

مصروف رحلة بمستند: يُسجَّل داخل رحلة مفتوحة (BR-10)، ويُقبل تلقائياً حتى حد السياسة، وما فوقه يحتاج اعتماداً ومرفقاً يثبته. المعتمد منه يُخصم من النقدية المتوقعة في الإغلاق اليومي. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TripId` | uniqueidentifier | لا |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `Category` | nvarchar(20) | لا |  | الفئة (مجموعة الأصناف أو نوع البند). القيم المسموحة: Fuel، Meals، Maintenance، Parking، Loading، Communication، Other. |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `Description` | nvarchar(300) | لا |  | وصف تفصيلي اختياري. |
| `AttachmentKey` | nvarchar(200) | نعم |  | صورة إيصال المصروف: مفتاح الملف في مخزن الملفات (الملف نفسه خارج القاعدة). |
| `AttachmentName` | nvarchar(200) | نعم |  | صورة إيصال المصروف: اسم الملف الأصلي كما رُفع. |
| `AttachmentType` | nvarchar(100) | نعم |  | صورة إيصال المصروف: نوع محتوى الملف (MIME) مثل image/jpeg أو application/pdf. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Approved، PendingApproval، Rejected. |
| `SpentAtUtc` | datetime2(7) | لا |  | وقت الصرف (UTC). |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Expenses_Amount`: `([Amount]>(0))`
- قيد `CK_Expenses_Category`: `([Category]=N'Other' OR [Category]=N'Communication' OR [Category]=N'Loading' OR [Category]=N'Parking' OR [Category]=N'Maintenance' OR [Category]=N'Meals' OR [Category]=N'Fuel')`
- قيد `CK_Expenses_Status`: `([Status]=N'Rejected' OR [Status]=N'PendingApproval' OR [Status]=N'Approved')`
- فهرس `IX_Expenses_CompanyId_Date` على (CompanyId, Date)
- فهرس `IX_Expenses_TripId_Status` على (TripId, Status)

### `field.GpsPoints`

نقطة تتبع: سجل إضافة فقط، لا يُعدَّل ولا يُحذف (يُؤرشف دورياً حسب سياسة الاحتفاظ NFR-11). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `TripId` | uniqueidentifier | لا |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `RecordedAtUtc` | datetime2(7) | لا |  | وقت التقاط النقطة على الجهاز (UTC). |
| `Latitude` | float | لا |  | خط العرض (درجات عشرية، WGS84). |
| `Longitude` | float | لا |  | خط الطول (درجات عشرية، WGS84). |
| `AccuracyMeters` | float | نعم |  | دقة الموقع بالمتر كما يقدّرها الجهاز. |
| `SpeedKmh` | float | نعم |  | السرعة لحظة الالتقاط (كم/س). |
| `IsMocked` | bit | لا |  | هل أبلغ الجهاز أن الموقع محاكى (تطبيق تزييف)؟ |
| `IsSuspicious` | bit | لا |  | نقطة مشبوهة: قفزة مستحيلة عن النقطة السابقة أو موقع محاكى. |

- قيد `CK_GpsPoints_Coordinates`: `([Latitude]>=(-90) AND [Latitude]<=(90) AND ([Longitude]>=(-180) AND [Longitude]<=(180)))`
- فهرس `IX_GpsPoints_RepId_RecordedAtUtc` على (RepId, RecordedAtUtc)
- فهرس `IX_GpsPoints_TripId_RecordedAtUtc` على (TripId, RecordedAtUtc)

### `field.Trips`

الرحلة اليومية (FR-17): تبدأ صباحاً وتُقفل مساءً، ولا تُسجَّل عملية ميدانية خارجها (BR-10). المسافة تُجمع من نقاط التتبع فقط (BR-12) بعد استبعاد النقاط غير الدقيقة أو المحاكاة أو المستحيلة. لا تخضع لسجل التدقيق العام: تتحدث مع كل دفعة نقاط، ونقاط التتبع نفسها هي السجل الثابت لها. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Open، Closed، ClosingPending = قدّم المندوب الإغلاق اليومي وفرق النقدية فوق التسامح: متوقفة…. |
| `StartedAtUtc` | datetime2(7) | لا |  | وقت بدء الرحلة (UTC). |
| `ClosedAtUtc` | datetime2(7) | نعم |  | وقت إغلاق الرحلة (UTC). |
| `DistanceMeters` | float | لا |  | المسافة المقطوعة بالمتر من النقاط السليمة. |
| `PointsCount` | int | لا |  | عدد نقاط الموقع المسجلة. |
| `SuspiciousPoints` | int | لا |  | عدد النقاط المشبوهة. |
| `LastLatitude` | float | نعم |  | خط عرض آخر نقطة (لعرض الخريطة اللحظية دون قراءة كل النقاط). |
| `LastLongitude` | float | نعم |  | خط طول آخر نقطة. |
| `LastPointAtUtc` | datetime2(7) | نعم |  | وقت آخر نقطة (UTC). |
| `LastSpeedKmh` | float | نعم |  | السرعة في آخر نقطة (كم/س). |
| `PlannedStops` | int | لا |  | عدد الزيارات المخططة لليوم لحظة البدء (لقياس الالتزام بالخطة). |
| `VisitsCount` | int | لا |  | عدد الزيارات في الرحلة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_Trips_Status`: `([Status]=N'ClosingPending' OR [Status]=N'Closed' OR [Status]=N'Open')`
- فهرس `IX_Trips_CompanyId_Date` على (CompanyId, Date)
- فهرس `IX_Trips_RepId_Date` على (RepId, Date)
- فهرس فريد `UX_Trips_OpenPerRep` على (RepId) حيث `([Status]='Open')`

### `field.Visits`

الزيارة (FR-19): عند فتحها يُقارن موقع المندوب بالنطاق الجغرافي للعميل. خارج النطاق = لا تُرفض، بل تُسجَّل استثناءً بسبب معتمد يظهر للمشرف (BR-11). زمن الزيارة من الوصول إلى الانصراف (FR-21). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TripId` | uniqueidentifier | لا |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `Planned` | bit | لا |  | هل الزيارة ضمن خطة اليوم المنشورة. |
| `PlannedSequence` | int | نعم |  | ترتيب العميل في خطة السير إن كانت الزيارة مخططة. |
| `CheckInAtUtc` | datetime2(7) | لا |  | وقت تسجيل الوصول (UTC). |
| `CheckInLatitude` | float | لا |  | خط عرض موقع المندوب عند الوصول. |
| `CheckInLongitude` | float | لا |  | خط طول موقع المندوب عند الوصول. |
| `AccuracyMeters` | float | نعم |  | دقة الموقع عند الوصول بالمتر. |
| `DistanceMeters` | float | لا |  | المسافة بين المندوب والعميل عند الوصول. |
| `GeofenceMeters` | int | لا |  | نصف قطر النطاق الجغرافي للعميل وقت الزيارة بالمتر. |
| `WithinGeofence` | bit | لا |  | هل كان المندوب داخل نطاق العميل عند الوصول؟ |
| `IsMockedLocation` | bit | لا |  | هل كان الموقع محاكى عند الوصول؟ |
| `ExceptionReason` | nvarchar(300) | نعم |  | سبب الوصول خارج النطاق (إلزامي حينها). |
| `CheckOutAtUtc` | datetime2(7) | نعم |  | وقت المغادرة (UTC). |
| `DurationMinutes` | int | نعم |  | مدة الزيارة بالدقائق. |
| `Outcome` | nvarchar(20) | نعم |  | نتيجة الزيارة. القيم المسموحة: Sale، Collection، NoOrder، ShopClosed، Other. |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Open، Completed. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Visits_Outcome`: `([Outcome]=N'Other' OR [Outcome]=N'ShopClosed' OR [Outcome]=N'NoOrder' OR [Outcome]=N'Collection' OR [Outcome]=N'Sale')`
- قيد `CK_Visits_Status`: `([Status]=N'Completed' OR [Status]=N'Open')`
- فهرس `IX_Visits_CompanyId_CheckInAtUtc` على (CompanyId, CheckInAtUtc)
- فهرس `IX_Visits_CustomerId_CheckInAtUtc` على (CustomerId, CheckInAtUtc)
- فهرس `IX_Visits_TripId_Status` على (TripId, Status)
- فهرس فريد `UX_Visits_OpenPerTrip` على (TripId) حيث `([Status]='Open')`

### `field.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 3

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `field.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-inv"></a>

## `inv`

المخزون: المواقع (مستودعات وسيارات) والأرصدة والحركات وطلبات التحميل والتحويلات والجرد.

```mermaid
erDiagram
    Counts ||--o{ CountLines : "StockCountId"
    Requests ||--o{ RequestLines : "StockRequestId"
    Transfers ||--o{ TransferLines : "StockTransferId"
    TransferVariances ||--o{ TransferVarianceLines : "TransferVarianceId"
```

### `inv.Balances`

رصيد صنف في موقع: إسقاط (Projection) يُحدَّث في معاملة الحركة نفسها، ويشير لآخر حركة أثرت فيه. لا يُعدَّل مباشرة أبداً، بل عبر StockLedger فقط. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `LocationId` | uniqueidentifier | لا |  | موقع المخزون (مستودع أو سيارة مندوب). |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب السجل (معرّف المستخدم). |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `Quantity` | decimal(18,4) | لا |  | الكمية بوحدة الصنف. |
| `LastMovementId` | uniqueidentifier | نعم |  | آخر حركة غيّرت الرصيد. |
| `UpdatedAtUtc` | datetime2(7) | لا |  | وقت آخر تحديث للرصيد (UTC). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_Balances_Quantity`: `([Quantity]>=(0))`
- فهرس فريد `IX_Balances_LocationId_ProductId` على (LocationId, ProductId)

### `inv.CountLines`

سطر جرد: الكمية في النظام مقابل المعدود فعلاً لصنف واحد. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `StockCountId` | uniqueidentifier | لا | FK → inv.Counts | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول inv.Counts. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `SystemQuantity` | decimal(18,4) | لا |  | الكمية في النظام لحظة الجرد. |
| `CountedQuantity` | decimal(18,4) | لا |  | الكمية المعدودة فعلاً؛ الفرق عن النظام تسوية تحتاج اعتماداً. |

- قيد `CK_CountLines_CountedQuantity`: `([CountedQuantity]>=(0))`
- فهرس `IX_CountLines_StockCountId` على (StockCountId)

### `inv.Counts`

جرد موقع مخزون (مستودع أو سيارة) بأسطره، يُعتمد ثم تُرحَّل فروقه حركات تسوية. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `LocationId` | uniqueidentifier | لا |  | موقع المخزون (مستودع أو سيارة مندوب). |
| `LocationName` | nvarchar(120) | لا |  | اسم الموقع المجرود (نسخة للعرض). |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب السجل (معرّف المستخدم). |
| `CountedById` | uniqueidentifier | لا |  | المستخدم الذي نفّذ الجرد. |
| `CountedByName` | nvarchar(200) | لا |  | اسم منفّذ الجرد. |
| `CountedAtUtc` | datetime2(7) | لا |  | وقت الجرد (UTC). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Submitted، Approved، Rejected. |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `ReviewedById` | uniqueidentifier | نعم |  | المستخدم الذي راجع السجل. |
| `ReviewedByName` | nvarchar(200) | نعم |  | اسم المراجع (نسخة للعرض). |
| `ReviewedAtUtc` | datetime2(7) | نعم |  | وقت المراجعة (UTC). |
| `ReviewNote` | nvarchar(500) | نعم |  | ملاحظة المراجع عند القبول أو الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Counts_Status`: `([Status]=N'Rejected' OR [Status]=N'Approved' OR [Status]=N'Submitted')`
- فهرس فريد `IX_Counts_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Counts_LocationId_Status` على (LocationId, Status)

### `inv.Locations`

موقع مخزني: مستودع فرع أو سيارة مندوب (مخزون متحرك). السيارة مربوطة بمندوبها وفريقه، فيرى المندوب سيارته فقط والمشرف سيارات فريقه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `Code` | nvarchar(20) | لا |  | الرمز المختصر الفريد داخل الشركة، يُستخدم في البحث والطباعة. |
| `Name` | nvarchar(120) | لا |  | الاسم الظاهر للمستخدمين. |
| `Kind` | nvarchar(20) | لا |  | نوع السجل. القيم المسموحة: Warehouse، Van، Variance = «فروق التحويل» للفرع: تُنسب إليه كميات النقص المعتمد (D5.7)،…. |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | نعم |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `PlateNumber` | nvarchar(20) | نعم |  | رقم لوحة السيارة (للسيارات فقط). |
| `IsActive` | bit | لا |  | هل السجل فعّال؟ غير الفعّال يبقى للتاريخ والتقارير ولا يظهر في الاختيارات الجديدة. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Locations_Kind`: `([Kind]=N'Variance' OR [Kind]=N'Van' OR [Kind]=N'Warehouse')`
- فهرس فريد `IX_Locations_CompanyId_Code` على (CompanyId, Code)
- فهرس `IX_Locations_RepId` على (RepId)

### `inv.Movements`

حركة مخزون: سجل إضافة فقط، لا يُعدَّل ولا يُحذف. الرصيد ناتج الحركات (BR-09)، وكل تصحيح يكون حركة جديدة (تسوية) لا تعديلاً لحركة سابقة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `LocationId` | uniqueidentifier | لا |  | موقع المخزون (مستودع أو سيارة مندوب). |
| `RepId` | uniqueidentifier | نعم |  | مندوب السيارة وفريقها (منسوخان من الموقع لمرشح النطاق). |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Quantity` | decimal(18,4) | لا |  | موجبة للداخل وسالبة للخارج. |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `Type` | nvarchar(20) | لا |  | النوع. القيم المسموحة: Opening، TransferOut، TransferIn، Sale، Return، Adjustment، Variance = تسوية فرق استلام تحويل (F5.5)، مستندها حالة الفرق.. |
| `DocumentKind` | nvarchar(20) | لا |  | نوع المستند الذي أحدث الحركة (تحويل، فاتورة، مرتجع، جرد...). |
| `DocumentId` | uniqueidentifier | لا |  | المستند الذي أحدث الحركة. |
| `DocumentNumber` | nvarchar(40) | لا |  | رقم المستند (نسخة للعرض). |
| `OccurredAtUtc` | datetime2(7) | لا |  | وقت الحركة (UTC). |
| `ByUserId` | uniqueidentifier | نعم |  | المستخدم الذي أحدث الحركة. |
| `ByName` | nvarchar(200) | لا |  | اسم من أحدث الحركة. |
| `BalanceAfter` | decimal(18,4) | لا |  | الرصيد بعد الحركة: يجعل كشف الحركة مقروءاً كدفتر أستاذ دون إعادة حساب. |

- قيد `CK_Movements_Quantity`: `([Quantity]<>(0))`
- قيد `CK_Movements_Type`: `([Type]=N'Variance' OR [Type]=N'Adjustment' OR [Type]=N'Return' OR [Type]=N'Sale' OR [Type]=N'TransferIn' OR [Type]=N'TransferOut' OR [Type]=N'Opening')`
- فهرس `IX_Movements_CompanyId_OccurredAtUtc` على (CompanyId, OccurredAtUtc)
- فهرس `IX_Movements_DocumentId` على (DocumentId)
- فهرس `IX_Movements_LocationId_ProductId_OccurredAtUtc` على (LocationId, ProductId, OccurredAtUtc)
- فهرس فريد `UX_Movements_TransferVarianceOnce` على (DocumentId, LocationId, ProductId) حيث `([DocumentKind]=N'TransferVariance')`

### `inv.RequestLines`

سطر صنف في طلب التحميل بالكمية المطلوبة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `StockRequestId` | uniqueidentifier | لا | FK → inv.Requests | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول inv.Requests. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `Quantity` | decimal(18,4) | لا |  | الكمية بوحدة الصنف. |

- قيد `CK_RequestLines_Quantity`: `([Quantity]>(0))`
- فهرس `IX_RequestLines_StockRequestId` على (StockRequestId)

### `inv.Requests`

طلب تحميل بضاعة من المندوب لسيارته، يُعالجه أمين المستودع بتحويل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `VanId` | uniqueidentifier | لا |  | سيارة المندوب (موقع المخزون) التي سيُحمَّل إليها. |
| `VanName` | nvarchar(120) | لا |  | اسم السيارة (نسخة للعرض). |
| `WarehouseId` | uniqueidentifier | لا |  | المستودع المرتبط بالسجل. |
| `WarehouseName` | nvarchar(120) | لا |  | اسم المستودع المطلوب منه (نسخة للعرض). |
| `NeededFor` | date | لا |  | اليوم الذي يحتاج فيه المندوب البضاعة. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Submitted، Loaded، Rejected، Cancelled. |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RejectReason` | nvarchar(500) | نعم |  | سبب الرفض. |
| `TransferId` | uniqueidentifier | نعم |  | التحويل الذي نُفّذ به الطلب. |
| `HandledById` | uniqueidentifier | نعم |  | أمين المستودع الذي عالج الطلب. |
| `HandledByName` | nvarchar(200) | نعم |  | اسم من عالج الطلب. |
| `HandledAtUtc` | datetime2(7) | نعم |  | وقت المعالجة (UTC). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Requests_Status`: `([Status]=N'Cancelled' OR [Status]=N'Rejected' OR [Status]=N'Loaded' OR [Status]=N'Submitted')`
- فهرس فريد `IX_Requests_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Requests_RepId_Status` على (RepId, Status)

### `inv.TransferLines`

سطر صنف في تحويل مخزون: المصروف من المصدر والمستلم في الوجهة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `StockTransferId` | uniqueidentifier | لا | FK → inv.Transfers | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول inv.Transfers. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `Dispatched` | decimal(18,4) | لا |  | الكمية المصروفة من موقع المصدر. |
| `Received` | decimal(18,4) | نعم |  | آخر عدد مبلَّغ في الوجهة، كاملاً وإن زاد على المصروف (D5.9). |
| `Entered` | decimal(18,4) | لا |  | ما دخل رصيد الوجهة من هذا السطر بالاستلام (لا يتجاوز المصروف)، فلا يُدخل مرتين في إعادة العدّ. |

- قيد `CK_TransferLines_Entered`: `([Entered]>=(0) AND [Entered]<=[Dispatched] AND ([Received] IS NULL OR [Entered]<=[Received]))`
- قيد `CK_TransferLines_Quantities`: `([Dispatched]>=(0) AND ([Received] IS NULL OR [Received]>=(0)))`
- فهرس `IX_TransferLines_StockTransferId` على (StockTransferId)

### `inv.Transfers`

تحويل مخزون بين موقعين (مستودع ← سيارة أو العكس) بمرحلتي صرف واستلام. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `Kind` | nvarchar(20) | لا |  | نوع السجل. القيم المسموحة: Loading = تحميل سيارة مندوب من المستودع (ناتج عن طلب مخزون).، Transfer = تحويل بين موقعين.، Return = إرجاع بضاعة من السيارة للمستودع.. |
| `FromLocationId` | uniqueidentifier | لا |  | موقع المصدر. |
| `FromName` | nvarchar(120) | لا |  | اسم المصدر (نسخة للعرض). |
| `ToLocationId` | uniqueidentifier | لا |  | موقع الوجهة. |
| `ToName` | nvarchar(120) | لا |  | اسم الوجهة (نسخة للعرض). |
| `TeamId` | uniqueidentifier | نعم |  | فريق السيارة الطرف في التحويل (لنطاق المشرف). |
| `RepId` | uniqueidentifier | نعم |  | مندوب السيارة الطرف في التحويل (لنطاق المندوب). |
| `RequestId` | uniqueidentifier | نعم |  | طلب التحميل الذي نشأ عنه التحويل. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: InTransit، Received، PendingVariance، Settled، Recount = رُفض الفرق أو أُعيد: ينتظر عدّاً جديداً من المستلم (جولة جدي…. |
| `DispatchedById` | uniqueidentifier | لا |  | من صرف البضاعة. |
| `DispatchedByName` | nvarchar(200) | لا |  | اسم من صرف البضاعة. |
| `DispatchedAtUtc` | datetime2(7) | لا |  | وقت الصرف (UTC). |
| `ReceivedById` | uniqueidentifier | نعم |  | من استلم البضاعة. |
| `ReceivedByName` | nvarchar(200) | نعم |  | اسم المستلم. |
| `ReceivedAtUtc` | datetime2(7) | نعم |  | وقت الاستلام (UTC). |
| `ReceiveNote` | nvarchar(500) | نعم |  | ملاحظة الاستلام. |
| `SettledByName` | nvarchar(200) | نعم |  | من سوّى فرق الاستلام (معتمد، أو system:auto-tolerance). |
| `SettledAtUtc` | datetime2(7) | نعم |  | وقت التسوية (UTC). |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `Round` | int | لا |  | جولات العدّ: 1 بعد الاستلام الأول، وتزيد بكل إعادة عدّ. |

- قيد `CK_Transfers_Kind`: `([Kind]=N'Return' OR [Kind]=N'Transfer' OR [Kind]=N'Loading')`
- قيد `CK_Transfers_Status`: `([Status]=N'Recount' OR [Status]=N'Settled' OR [Status]=N'PendingVariance' OR [Status]=N'Received' OR [Status]=N'InTransit')`
- فهرس فريد `IX_Transfers_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Transfers_ToLocationId_Status` على (ToLocationId, Status)

### `inv.TransferVarianceLines`

صنف في حالة الفرق: المصروف في هذا التحويل والمبلَّغ كاملاً، والنقص والزيادة منفصلين، وتكلفة لحظة الصرف، وسبب المستلم، ومكان البضاعة وحالتها والطرف المنسوب إليه منفصلة (D5.7، القرار 1)، ونسبة الكمية بعد التسوية. — عدد السطور الحالي: 18

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `TransferVarianceId` | uniqueidentifier | لا | FK → inv.TransferVariances | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول inv.TransferVariances. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة لحظة الصرف (لقطة من سطر التحويل)، وبها تُقيَّم الحركة. |
| `Dispatched` | decimal(18,4) | لا |  | المصروف في هذا التحويل وحده. |
| `Reported` | decimal(18,4) | لا |  | العدد المبلَّغ كاملاً وإن زاد على المصروف (D5.9). |
| `Shortage` | decimal(18,4) | لا |  | النقص في الصنف (المرسل − المبلَّغ إن نقص)، دون مقاصة بالزيادة. |
| `Overage` | decimal(18,4) | لا |  | الزيادة في الصنف (المبلَّغ − المرسل إن زاد)، دون مقاصة بالنقص. |
| `Reason` | nvarchar(20) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. القيم المسموحة: ShortDispatched = نقص في الصرف: المرسل لم يصرف الكمية كاملة.، Damaged = تالف: وصلت البضاعة تالفة، فهي في الوجهة معزولة لا تُباع، في…، Lost = مفقود: لم تصل، ومكانها غير معروف.، OverDispatched = زيادة في الصرف: عدّ المستلم أكثر من المصروف (D5.9).. |
| `Place` | nvarchar(20) | لا |  | مكان البضاعة: غير معروف، في المصدر، في الوجهة. القيم المسموحة: Unknown = غير معروف (المفقود).، Source = في المصدر بادعاء المستلم (نقص في الصرف)، حتى يرد المرسل.، Destination = في الوجهة (التالف المعزول، والزيادة المعلّقة).. |
| `Condition` | nvarchar(20) | لا |  | حالة البضاعة: لم يُتحقق منها، تالفة معزولة، مفقودة، سليمة معلّقة. القيم المسموحة: Unverified = لم يتحقق منها أحد (نقص في الصرف بادعاء المستلم).، Damaged = تالفة معزولة، خارج المتاح للبيع.، Missing = مفقودة.، Sound = سليمة (الزيادة المعلّقة): خارج المتاح للبيع حتى التسوية المع…. |
| `ClaimedAgainst` | nvarchar(20) | لا |  | الطرف المدَّعى عليه بسبب المستلم: المرسل، أو غير محدد (الطريق). ادعاء لا حكم. القيم المسموحة: Sender = المرسل (نقص أو زيادة في الصرف).، Undetermined = غير محدد: خسارة طريق (تلف أو فقد).. |
| `Attribution` | nvarchar(30) | لا |  | نسبة الخسارة بعد التنفيذ: موقع «فروق التحويل»، أو من المصدر إلى الوجهة، أو إثبات في الوجهة. القيم المسموحة: None = لم يُسوَّ بعد.، TransferVariance = النقص على موقع «فروق التحويل» للفرع.، SourceToDestination = زيادة أكد المرسل صرفها: تصحيح من المصدر إلى الوجهة.، Destination = زيادة مجهولة المصدر أُثبتت في الوجهة بتكلفة الصرف (القرار 5)…. |
| `UnknownSource` | bit | لا |  | زيادة لم يؤكد المرسل صرفها (اعترض أو لم يرد): تُثبت في الوجهة كمية مجهولة المصدر (القرار 5). |

- قيد `CK_TransferVarianceLines_Attribution`: `([Attribution]=N'Destination' OR [Attribution]=N'SourceToDestination' OR [Attribution]=N'TransferVariance' OR [Attribution]=N'None')`
- قيد `CK_TransferVarianceLines_ClaimedAgainst`: `([ClaimedAgainst]=N'Undetermined' OR [ClaimedAgainst]=N'Sender')`
- قيد `CK_TransferVarianceLines_Condition`: `([Condition]=N'Sound' OR [Condition]=N'Missing' OR [Condition]=N'Damaged' OR [Condition]=N'Unverified')`
- قيد `CK_TransferVarianceLines_Place`: `([Place]=N'Destination' OR [Place]=N'Source' OR [Place]=N'Unknown')`
- قيد `CK_TransferVarianceLines_Quantities`: `([Dispatched]>=(0) AND [Reported]>=(0) AND [Shortage]>=(0) AND [Overage]>=(0) AND ([Shortage]=(0) OR [Overage]=(0)) AND ([Shortage]+[Overage])>(0) AND [UnitCost]>=(0))`
- قيد `CK_TransferVarianceLines_Reason`: `([Reason]=N'OverDispatched' OR [Reason]=N'Lost' OR [Reason]=N'Damaged' OR [Reason]=N'ShortDispatched')`
- فهرس فريد `IX_TransferVarianceLines_TransferVarianceId_ProductId` على (TransferVarianceId, ProductId)

### `inv.TransferVariances`

حالة فرق استلام لجولة عدّ واحدة من تحويل (F5.5). نطاقها الدفعة الحالية وحدها: الفرق = المبلَّغ − المصروف في هذا السند، ورصيد الوجهة السابق لا يدخلها. تحمل الحقول المنفصلة (D5.7): مكان البضاعة وحالتها لكل صنف، والعهدة، والمتابعة، ومن تُسمع إفادته، والطرف المنسوب إليه، وحالة المسؤولية، ونسبة الخسارة، والمسؤولية المالية («غير محددة» دائماً هنا). السماع قبل الاعتماد: المرسل يُسمع دائماً، وسماعه لا يحمّله شيئاً؛ ثم يقرر معتمد مستقل في المحرك (D5.8). — عدد السطور الحالي: 16

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب السجل (معرّف المستخدم). |
| `TransferId` | uniqueidentifier | لا |  | التحويل الذي اكتُشف الفرق عند استلامه. |
| `TransferNumber` | nvarchar(40) | لا |  | رقم التحويل كما كان وقت الاستلام. |
| `Round` | int | لا |  | جولة العدّ في التحويل (1 للاستلام الأول، وتزيد بكل إعادة عدّ). |
| `FromLocationId` | uniqueidentifier | لا |  | موقع المصدر (المرسل). |
| `FromName` | nvarchar(120) | لا |  | اسم موقع المصدر وقت الاستلام. |
| `ToLocationId` | uniqueidentifier | لا |  | موقع الوجهة (المستلم). |
| `ToName` | nvarchar(120) | لا |  | اسم موقع الوجهة وقت الاستلام. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: AutoSettled = سُوّي آلياً ضمن حد التسامح (system:auto-tolerance).، AwaitingStatement = بانتظار إفادة الطرف المسموعة إفادته، بمهلة.، AwaitingApproval = بانتظار قرار معتمد مستقل في محرك الاعتماد.، Settled = اعتُمد ونُفّذت حركاته.، SettlementFailed = اعتُمد وتعذّر تنفيذه (رصيد أو تكلفة أو جرد مفتوح)؛ يبقى مفتو…، SentToRecount = رُفض أو أُعيد: يُعاد عدّ التحويل وتُفتح جولة جديدة.. |
| `BusinessDay` | date | لا |  | يوم العمل بتوقيت الشركة، للسقف اليومي للتسويات الآلية (القرار 3). |
| `DocumentValue` | decimal(18,4) | لا |  | قيمة فروق المستند بتكلفة الصرف، النقص والزيادة دون مقاصة. |
| `SenderId` | uniqueidentifier | لا |  | من صرف التحويل من المصدر. |
| `SenderName` | nvarchar(200) | لا |  | اسم المرسل وقت الاستلام. |
| `ReceiverId` | uniqueidentifier | لا |  | من أكد الاستلام وعدّ البضاعة. |
| `ReceiverName` | nvarchar(200) | لا |  | اسم المستلم وقت الاستلام. |
| `ReceiveNote` | nvarchar(500) | نعم |  | ملاحظة المستلم عند الاستلام. |
| `CustodyHolderId` | uniqueidentifier | لا |  | العهدة: من كانت البضاعة في عهدته عند اكتشاف الفرق (المستلم، في موقع الوجهة). |
| `CustodyHolderName` | nvarchar(200) | لا |  | اسم من البضاعة في عهدته. |
| `FollowUp` | nvarchar(20) | لا |  | المتابعة: من عليه الإجراء التالي الآن. القيم المسموحة: None، Sender = المرسل: إفادته.، Approver = معتمد مستقل: القرار، أو إعادة التنفيذ بعد تعذّره.، Receiver = المستلم: إعادة العدّ.. |
| `StatementPartyId` | uniqueidentifier | لا |  | من تُسمع إفادته: المرسل دائماً. |
| `StatementPartyName` | nvarchar(200) | لا |  | اسم من تُسمع إفادته. |
| `StatementStatus` | nvarchar(20) | لا |  | حالة الإفادة: لم تُطلب، مطلوبة، أكّد، اعترض، لم يرد. القيم المسموحة: NotRequested = لم تُطلب (سُوّي الفرق آلياً).، Requested = طُلبت وتنتظر الرد.، Confirmed = أكد الطرف ما ادعاه المستلم.، Contested = اعترض الطرف.، NoResponse = انقضت المهلة دون رد: يُصعَّد ولا يُعد موافقة (القرار 2).. |
| `StatementNote` | nvarchar(500) | نعم |  | نص إفادة الطرف (سبب الاعتراض أو تعليق التأكيد). |
| `StatementRequestedAtUtc` | datetime2(7) | نعم |  | وقت طلب الإفادة وإتاحتها للطرف؛ تبدأ منه المهلة. |
| `StatementDueAtUtc` | datetime2(7) | نعم |  | مهلة الرد؛ بعدها يُصعَّد «لم يرد» (القرار 2). |
| `StatementAtUtc` | datetime2(7) | نعم |  | وقت رد الطرف، أو وقت تسجيل «لم يرد». |
| `ResponsibilityStatus` | nvarchar(20) | لا |  | المسؤولية عن الفرق: غير محسومة حتى تنفيذ القرار، ثم محسومة بنتيجته. القيم المسموحة: Undetermined، Determined. |
| `ResponsibilityNote` | nvarchar(300) | نعم |  | بِمَ حُسمت المسؤولية عند التنفيذ. |
| `FinancialLiability` | nvarchar(20) | لا |  | المسؤولية المالية الشخصية: غير محددة حتى قرار لاحق (سبرنت 9). القيم المسموحة: Undetermined. |
| `Evaluation` | nvarchar(max) | لا |  | تقييم التسامح كاملاً بإصدار السياسات وحساب القرار (JSON)، مؤهلاً كان أو لا. |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `DecidedAtUtc` | datetime2(7) | نعم |  | وقت اتخاذ القرار بالاعتماد أو الرفض (UTC). |
| `SettledAtUtc` | datetime2(7) | نعم |  | وقت تنفيذ التسوية بحركاتها. |
| `FailureReason` | nvarchar(500) | نعم |  | سبب آخر تعذّر في التنفيذ. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_TransferVariances_DocumentValue`: `([DocumentValue]>=(0))`
- قيد `CK_TransferVariances_FinancialLiability`: `([FinancialLiability]=N'Undetermined')`
- قيد `CK_TransferVariances_FollowUp`: `([FollowUp]=N'Receiver' OR [FollowUp]=N'Approver' OR [FollowUp]=N'Sender' OR [FollowUp]=N'None')`
- قيد `CK_TransferVariances_Responsibility`: `([ResponsibilityStatus]=N'Determined' AND ([Status]=N'Settled' OR [Status]=N'AutoSettled') OR [ResponsibilityStatus]=N'Undetermined' AND NOT ([Status]=N'Settled' OR [Status]=N'AutoSettled'))`
- قيد `CK_TransferVariances_ResponsibilityStatus`: `([ResponsibilityStatus]=N'Determined' OR [ResponsibilityStatus]=N'Undetermined')`
- قيد `CK_TransferVariances_StatementStatus`: `([StatementStatus]=N'NoResponse' OR [StatementStatus]=N'Contested' OR [StatementStatus]=N'Confirmed' OR [StatementStatus]=N'Requested' OR [StatementStatus]=N'NotRequested')`
- قيد `CK_TransferVariances_Status`: `([Status]=N'SentToRecount' OR [Status]=N'SettlementFailed' OR [Status]=N'Settled' OR [Status]=N'AwaitingApproval' OR [Status]=N'AwaitingStatement' OR [Status]=N'AutoSettled')`
- فهرس `IX_TransferVariances_CompanyId_CreatedAtUtc` على (CompanyId, CreatedAtUtc)
- فهرس `IX_TransferVariances_ReceiverId_BusinessDay_Status` على (ReceiverId, BusinessDay, Status)
- فهرس `IX_TransferVariances_Status_StatementDueAtUtc` على (Status, StatementDueAtUtc)
- فهرس `IX_TransferVariances_ToLocationId_Status` على (ToLocationId, Status)
- فهرس فريد `IX_TransferVariances_TransferId_Round` على (TransferId, Round)

### `inv.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `inv.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-sales"></a>

## `sales`

المبيعات المباشرة: الفواتير وأسطرها والمرتجعات وسندات القبض وتوزيعها والإشعارات الدائنة.

```mermaid
erDiagram
    Invoices ||--o{ InvoiceLines : "InvoiceId"
    Receipts ||--o{ ReceiptAllocations : "ReceiptId"
    Returns ||--o{ ReturnLines : "SalesReturnId"
```

### `sales.CreditNotes`

الإشعار الدائن (FR-12): رصيد دائن للعميل حين تزيد قيمة المرتجع عن المتبقي على فاتورته (كأن تكون مسددة). يُخفّض ذمة العميل الإجمالية، ويظهر في كشف حسابه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `InvoiceId` | uniqueidentifier | لا |  | الفاتورة المرتبطة بالسجل. |
| `InvoiceNumber` | nvarchar(40) | لا |  | رقم الفاتورة المرتبطة (نسخة للعرض). |
| `SalesReturnId` | uniqueidentifier | نعم |  | المرتجع الذي صدر عنه الإشعار. |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `Reason` | nvarchar(300) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `NoteDate` | date | لا |  | تاريخ الإشعار. |
| `IssuedAtUtc` | datetime2(7) | لا |  | وقت الإصدار (UTC). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `AppliedToInvoice` | decimal(18,4) | لا |  | ما خُصم من رصيد الفاتورة نفسها؛ الباقي (Amount − AppliedToInvoice) رصيد دائن قائم للعميل. |
| `IssuedByName` | nvarchar(200) | نعم |  | اسم المصدِر. |

- قيد `CK_CreditNotes_Amount`: `([Amount]>(0))`
- فهرس فريد `IX_CreditNotes_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_CreditNotes_CustomerId` على (CustomerId)
- فهرس `IX_CreditNotes_InvoiceId` على (InvoiceId)

### `sales.CustomerErpBalances`

آخر رصيد ذمة سُحب للعميل من الـ ERP (F7.5، D7.3): من الاستعلام اللحظي عند البيع أو من مسار المزامنة. سطر لكل عميل. يُستعمل حين يتعذّر الاستعلام اللحظي ما دام سحبه أحدث من 24 ساعة، فإن قدم مُنع الآجل. قيمة نسخة لا قرار تجاري، فلا تُدقق. — عدد السطور الحالي: 7

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `Balance` | decimal(18,4) | لا |  | رصيد ذمة العميل في الـ ERP حتى AsOfUtc: ما عليه ناقص ما له. |
| `AsOfUtc` | datetime2(7) | لا |  | الرصيد يشمل كل مستند رحّله الـ ERP حتى هذا الوقت (بساعته). |
| `PulledAtUtc` | datetime2(7) | لا |  | متى سحبته المنصة: أساس عمر الرصيد المحفوظ. |

- فهرس `IX_CustomerErpBalances_CompanyId` على (CompanyId)
- فهرس فريد `IX_CustomerErpBalances_CustomerId` على (CustomerId)

### `sales.InvoiceLines`

سطر الفاتورة: السعر والخصم والضريبة، وتكلفة البضاعة المثبّتة لحظة البيع (BR-15). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `InvoiceId` | uniqueidentifier | لا | FK → sales.Invoices | الفاتورة المرتبطة بالسجل. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Category` | nvarchar(100) | لا |  | الفئة (مجموعة الأصناف أو نوع البند). |
| `Unit` | nvarchar(30) | لا |  | وحدة البيع (كرتون، حبة، كيس...). |
| `Quantity` | decimal(18,4) | لا |  | الكمية بوحدة الصنف. |
| `ListPrice` | decimal(18,4) | لا |  | سعر الوحدة من قائمة الأسعار. |
| `MinPrice` | decimal(18,4) | لا |  | أدنى سعر مسموح وقت البيع. |
| `AutoDiscountPercent` | decimal(18,4) | لا |  | نسبة الخصم الآلي من قاعدة الكمية. |
| `AutoRuleName` | nvarchar(120) | نعم |  | اسم قاعدة الخصم الآلي المطبّقة. |
| `ManualDiscountPercent` | decimal(18,4) | لا |  | نسبة الخصم اليدوي الذي منحه المندوب. |
| `DiscountPercent` | decimal(18,4) | لا |  | نسبة الخصم الكلية (الآلي + اليدوي). |
| `UnitPrice` | decimal(18,4) | لا |  | سعر الوحدة بعد الخصم. |
| `GrossAmount` | decimal(18,4) | لا |  | إجمالي السطر قبل الخصم. |
| `DiscountAmount` | decimal(18,4) | لا |  | قيمة الخصم. |
| `NetAmount` | decimal(18,4) | لا |  | صافي السطر بعد الخصم وقبل الضريبة. |
| `TaxRate` | decimal(18,4) | لا |  | نسبة الضريبة المئوية المطبّقة وقت العملية. |
| `TaxAmount` | decimal(18,4) | لا |  | قيمة الضريبة. |
| `LineTotal` | decimal(18,4) | لا |  | إجمالي السطر شاملاً الضريبة. |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `CostAmount` | decimal(18,4) | لا |  | تكلفة البضاعة (الكمية × تكلفة الوحدة) لحساب مجمل الربح. |
| `ReturnedQuantity` | decimal(18,4) | لا |  | ما أُرجع من كمية السطر؛ لا يتجاوز المباع. |

- قيد `CK_InvoiceLines_Amounts`: `([UnitPrice]>=(0) AND [NetAmount]>=(0) AND [TaxAmount]>=(0))`
- قيد `CK_InvoiceLines_DiscountPercent`: `([DiscountPercent]>=(0) AND [DiscountPercent]<=(100))`
- قيد `CK_InvoiceLines_Quantity`: `([Quantity]>(0))`
- قيد `CK_InvoiceLines_ReturnedQuantity`: `([ReturnedQuantity]>=(0) AND [ReturnedQuantity]<=[Quantity])`
- قيد `CK_InvoiceLines_TaxRate`: `([TaxRate]>=(0) AND [TaxRate]<=(100))`
- فهرس `IX_InvoiceLines_InvoiceId` على (InvoiceId)
- فهرس `IX_InvoiceLines_ProductId` على (ProductId)

### `sales.Invoices`

الفاتورة (FR-09): مرتبطة بالزيارة، مسعّرة بقائمة العميل، برقم رسمي يصدره الخادم عند الترحيل. قبل الترحيل: إما مرحّلة مباشرة، أو «بانتظار الاعتماد» إن تجاوزت الحد الائتماني أو صلاحية الخصم (BR-06). بعد الترحيل: ثابتة (BR-07)، ويتغير رصيدها فقط بالتحصيل والمرتجعات. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | نعم |  | الرقم الرسمي (INV-HQ-2026-000123)؛ فارغ حتى الترحيل فلا تُستهلك أرقام لفواتير مرفوضة. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `PriceListId` | uniqueidentifier | نعم |  | قائمة الأسعار المطبّقة. |
| `PriceListName` | nvarchar(120) | نعم |  | اسم قائمة الأسعار المطبّقة (نسخة للعرض). |
| `VisitId` | uniqueidentifier | نعم |  | الزيارة التي وقع خلالها السجل. |
| `TripId` | uniqueidentifier | نعم |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `PaymentType` | nvarchar(10) | لا |  | نوع الدفع. القيم المسموحة: Cash = نقدي: تُسدَّد الفاتورة لحظة إصدارها بسند قبض تلقائي.، Credit = آجل: تُقيَّد ذمة على العميل حتى تاريخ الاستحقاق.. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: PendingApproval = تجاوزت الحد الائتماني أو صلاحية الخصم: موقوفة بلا رقم ولا أث…، Posted = مرحّلة برقم رسمي: لا تُعدَّل ولا تُلغى (BR-07).، Rejected = رُفض طلب اعتمادها: أُلغيت دون أي أثر.، Cancelled = ألغاها المندوب قبل اعتمادها.. |
| `ApprovalReasons` | int | لا |  | أسباب حاجة الفاتورة للاعتماد (قد تجتمع أكثر من سبب). القيم المسموحة: None، CreditLimit، Discount. |
| `InvoiceDate` | date | لا |  | تاريخ الفاتورة (بتوقيت الشركة)، ويُحدَّث لتاريخ الترحيل. |
| `DueDate` | date | لا |  | تاريخ الاستحقاق بحسب أجل السداد. |
| `PostedAtUtc` | datetime2(7) | نعم |  | وقت الترحيل (UTC)؛ بعده لا يُعدَّل المستند. |
| `GrossAmount` | decimal(18,4) | لا |  | إجمالي الفاتورة قبل الخصم. |
| `DiscountAmount` | decimal(18,4) | لا |  | إجمالي الخصم. |
| `NetAmount` | decimal(18,4) | لا |  | صافي الفاتورة قبل الضريبة. |
| `TaxAmount` | decimal(18,4) | لا |  | إجمالي الضريبة. |
| `Total` | decimal(18,4) | لا |  | الإجمالي شاملاً الضريبة بعد الخصومات. |
| `CostAmount` | decimal(18,4) | لا |  | تكلفة البضاعة المثبّتة لحظة البيع (BR-15). |
| `PaidAmount` | decimal(18,4) | لا |  | ما سُدّد من الفاتورة. |
| `ReturnedAmount` | decimal(18,4) | لا |  | قيمة المرتجعات المخصومة من رصيد الفاتورة. |
| `Balance` | decimal(18,4) | لا |  | المتبقي على الفاتورة: الإجمالي − المحصَّل − المرتجع − المخصوم بإشعارات دائنة. يُخزَّن لاستعلامات الذمم والأعمار. |
| `CreditLimitAtSale` | decimal(18,4) | لا |  | حد العميل الائتماني وقت البيع (لقرار الاعتماد). |
| `OpenBalanceAtSale` | decimal(18,4) | لا |  | رصيد العميل المفتوح وقت البيع. |
| `RepMaxDiscountAtSale` | decimal(18,4) | لا |  | أقصى خصم مسموح للمندوب وقت البيع؛ ما تجاوزه يحتاج اعتماداً. |
| `DecidedById` | uniqueidentifier | نعم |  | صاحب قرار الاعتماد أو الرفض. |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecidedAtUtc` | datetime2(7) | نعم |  | وقت اتخاذ القرار بالاعتماد أو الرفض (UTC). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `IsMigrated` | bit | لا |  | فاتورة تاريخية منقولة من النظام السابق (رصيد افتتاحي للذمم، بلا أثر مخزني). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `CreditedAmount` | decimal(18,4) | لا |  | ما خُصم من رصيد الفاتورة بإشعارات دائنة (تصحيح مالي بعد الترحيل، BR-07). |
| `DocumentId` | uniqueidentifier | لا |  | هوية المستند التجاري (F7.1): يولّدها الجهاز لكل بيع ويبقيها ثابتة مع كل إعادة وإن تغيّر مفتاح الطلب، بقيد فريد (الشركة، المعرّف). فالفاتورة نفسها لا تُنشأ مرتين، وفاتورتان متطابقتان بمعرّفين مختلفين بيعان مستقلان. |
| `SourceHash` | char(64) | نعم |  | بصمة محتوى المستند كما أُرسل أول مرة: المعرّف نفسه بمحتوى آخر يُرفض ولا يعيد هذه الفاتورة. فارغة للمنقول. |
| `CreditBalanceAsOfUtc` | datetime2(7) | نعم |  | وقت الرصيد في الـ ERP الذي قيس عليه الحد (للحظي والمحفوظ). |
| `CreditSource` | nvarchar(10) | لا |  | مصدر الرصيد الذي قيس عليه الحد (F7.5): لحظي، أو آخر مسحوب بعلامة، أو محلي؛ ولا شيء للنقدي. القيم المسموحة: None = فاتورة نقدية: لا فحص ائتماني.، Live = الرصيد اللحظي من الـ ERP + المستندات المحلية غير المنعكسة في…، Cached = آخر رصيد مسحوب (أحدث من 24 ساعة) لتعذّر اللحظي: علامة على ال…، Local = لا ERP للعميل (غير مربوط بعد) أو للبيئة: الذمة المحلية وحدها…. |
| `ErpPostedAtUtc` | datetime2(7) | نعم |  | وقت ترحيل الفاتورة في الـ ERP بساعته (F7.7). الفاتورة المرحّلة هناك في هذا الوقت أو قبل وقت رصيد سُحب داخلة فيه، فلا تُضاف إليه؛ وما سواها «غير منعكس» يُضاف (F7.5). فارغ = لم تُرحَّل هناك بعد. |

- قيد `CK_Invoices_Amounts`: `([GrossAmount]>=(0) AND [DiscountAmount]>=(0) AND [NetAmount]>=(0) AND [TaxAmount]>=(0) AND [Total]>=(0))`
- قيد `CK_Invoices_CreditSource`: `([CreditSource]=N'Local' OR [CreditSource]=N'Cached' OR [CreditSource]=N'Live' OR [CreditSource]=N'None')`
- قيد `CK_Invoices_PaidAmount`: `([PaidAmount]>=(0))`
- قيد `CK_Invoices_PaymentType`: `([PaymentType]=N'Credit' OR [PaymentType]=N'Cash')`
- قيد `CK_Invoices_Status`: `([Status]=N'Cancelled' OR [Status]=N'Rejected' OR [Status]=N'Posted' OR [Status]=N'PendingApproval')`
- فهرس فريد `IX_Invoices_CompanyId_DocumentId` على (CompanyId, DocumentId)
- فهرس `IX_Invoices_CompanyId_InvoiceDate` على (CompanyId, InvoiceDate)
- فهرس فريد `IX_Invoices_CompanyId_Number` على (CompanyId, Number) حيث `([Number] IS NOT NULL)`
- فهرس `IX_Invoices_CustomerId_Status_Balance` على (CustomerId, Status, Balance)
- فهرس `IX_Invoices_RepId_InvoiceDate` على (RepId, InvoiceDate)

### `sales.ReceiptAllocations`

توزيع جزء من السند على فاتورة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `ReceiptId` | uniqueidentifier | لا | FK → sales.Receipts | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول sales.Receipts. |
| `InvoiceId` | uniqueidentifier | لا |  | الفاتورة المرتبطة بالسجل. |
| `InvoiceNumber` | nvarchar(40) | لا |  | رقم الفاتورة المرتبطة (نسخة للعرض). |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |

- قيد `CK_ReceiptAllocations_Amount`: `([Amount]>(0))`
- فهرس `IX_ReceiptAllocations_InvoiceId` على (InvoiceId)
- فهرس `IX_ReceiptAllocations_ReceiptId` على (ReceiptId)

### `sales.Receipts`

سند القبض (FR-11، UC-11): مبلغ يسدده العميل، يُوزَّع على فواتيره المرحّلة، ومجموع التوزيع يساوي مبلغ السند بالضبط (BR-08). يُرحَّل فوراً برقم رسمي ولا يُعدَّل بعدها. السند النقدي يدخل نقدية عهدة المندوب (تُطابَق في الإغلاق اليومي). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المحصِّل (المندوب). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `Method` | nvarchar(20) | لا |  | طريقة الدفع. القيم المسموحة: Cash، Cheque، BankTransfer. |
| `Reference` | nvarchar(60) | نعم |  | رقم الشيك أو مرجع الحوالة. |
| `ReceiptDate` | date | لا |  | تاريخ السند. |
| `ReceivedAtUtc` | datetime2(7) | لا |  | وقت الاستلام (UTC). |
| `VisitId` | uniqueidentifier | نعم |  | الزيارة التي وقع خلالها السجل. |
| `IsAutomatic` | bit | لا |  | سند تلقائي لفاتورة نقدية (يُنشأ مع الفاتورة نفسها). |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `DocumentId` | uniqueidentifier | لا |  | هوية المستند التجاري (F7.1): يولّدها الجهاز للسند وتبقى ثابتة مع كل إعادة، بقيد فريد (الشركة، المعرّف). السند التلقائي للفاتورة النقدية يأخذ معرّفه هو. |
| `SourceHash` | char(64) | نعم |  | بصمة محتوى السند كما أُرسل أول مرة. فارغة للسند التلقائي. |

- قيد `CK_Receipts_Amount`: `([Amount]>(0))`
- قيد `CK_Receipts_Method`: `([Method]=N'BankTransfer' OR [Method]=N'Cheque' OR [Method]=N'Cash')`
- فهرس فريد `IX_Receipts_CompanyId_DocumentId` على (CompanyId, DocumentId)
- فهرس فريد `IX_Receipts_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Receipts_CustomerId` على (CustomerId)
- فهرس `IX_Receipts_RepId_ReceiptDate` على (RepId, ReceiptDate)

### `sales.ReturnLines`

سطر صنف مُرجع من فاتورة، بكميته وحالته. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `SalesReturnId` | uniqueidentifier | لا | FK → sales.Returns | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول sales.Returns. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Unit` | nvarchar(30) | لا |  | وحدة البيع (كرتون، حبة، كيس...). |
| `Quantity` | decimal(18,4) | لا |  | الكمية بوحدة الصنف. |
| `Condition` | nvarchar(10) | لا |  | حالة البضاعة المرتجعة: السليمة تعود للمخزون، والتالفة خسارة. القيم المسموحة: Sound، Damaged. |
| `UnitPrice` | decimal(18,4) | لا |  | قيمة الوحدة كما بيعت (بعد الخصم وشاملة الضريبة). |
| `Amount` | decimal(18,4) | لا |  | المبلغ بالعملة المحلية. |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة الأصلية من سطر الفاتورة (BR-15)، لا التكلفة الحالية. |
| `CostAmount` | decimal(18,4) | لا |  | تكلفة البضاعة (الكمية × تكلفة الوحدة) لحساب مجمل الربح. |

- قيد `CK_ReturnLines_Condition`: `([Condition]=N'Damaged' OR [Condition]=N'Sound')`
- قيد `CK_ReturnLines_Quantity`: `([Quantity]>(0))`
- فهرس `IX_ReturnLines_SalesReturnId` على (SalesReturnId)

### `sales.Returns`

المرتجع (FR-12، UC-12): مرتبط بالفاتورة الأصلية، لا يتجاوز المتبقي من كل سطر، وضمن مدة السماح. يُرفع للاعتماد؛ وعند اعتماده يُرحَّل برقم رسمي فيعود السليم لمخزون السيارة ويُعزل التالف، ويُخصم من رصيد الفاتورة، وما زاد عن رصيدها يصدر به إشعار دائن. يُعكس أثره بالتكلفة الأصلية للسطر (BR-15). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | نعم |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | لا |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `CustomerId` | uniqueidentifier | لا |  | العميل المرتبط بالسجل. |
| `CustomerCode` | nvarchar(20) | لا |  | رمز العميل وقت التسجيل (نسخة للعرض والبحث). |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `InvoiceId` | uniqueidentifier | لا |  | الفاتورة المرتبطة بالسجل. |
| `InvoiceNumber` | nvarchar(40) | لا |  | رقم الفاتورة المرتبطة (نسخة للعرض). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: PendingApproval، Posted، Rejected. |
| `Reason` | nvarchar(300) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `RequestedAtUtc` | datetime2(7) | لا |  | وقت تقديم الطلب (UTC). |
| `Total` | decimal(18,4) | لا |  | الإجمالي شاملاً الضريبة بعد الخصومات. |
| `CostAmount` | decimal(18,4) | لا |  | التكلفة الأصلية للكميات المرتجعة (تُعكس بها الربحية). |
| `AppliedToInvoice` | decimal(18,4) | لا |  | ما خُصم من رصيد الفاتورة الأصلية. |
| `CreditNoteAmount` | decimal(18,4) | لا |  | ما زاد عن رصيد الفاتورة فصدر به إشعار دائن. |
| `CreditNoteId` | uniqueidentifier | نعم |  | الإشعار الدائن الصادر عن المرتجع. |
| `DecidedById` | uniqueidentifier | نعم |  | صاحب قرار اعتماد المرتجع. |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecidedAtUtc` | datetime2(7) | نعم |  | وقت اتخاذ القرار بالاعتماد أو الرفض (UTC). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `DocumentId` | uniqueidentifier | لا |  | هوية المستند التجاري (F7.1): ثابتة مع كل إعادة لطلب المرتجع نفسه، بقيد فريد (الشركة، المعرّف). |
| `SourceHash` | char(64) | نعم |  | بصمة محتوى الطلب كما أُرسل أول مرة. |

- قيد `CK_Returns_Status`: `([Status]=N'Rejected' OR [Status]=N'Posted' OR [Status]=N'PendingApproval')`
- فهرس فريد `IX_Returns_CompanyId_DocumentId` على (CompanyId, DocumentId)
- فهرس فريد `IX_Returns_CompanyId_Number` على (CompanyId, Number) حيث `([Number] IS NOT NULL)`
- فهرس `IX_Returns_InvoiceId_Status` على (InvoiceId, Status)

### `sales.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 3

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `sales.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-dist"></a>

## `dist`

قناة الموزعين والوكلاء: طلبيات الشركاء وتحصيلها ومرتجعاتها والشحنات والحملات الترويجية.

```mermaid
erDiagram
    Orders ||--o{ OrderLines : "OrderId"
    Receipts ||--o{ ReceiptAllocations : "ReceiptId"
    Returns ||--o{ ReturnLines : "ReturnId"
```

### `dist.Campaigns`

حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيام الحملة على مركز ربحيته. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `PartnerId` | uniqueidentifier | لا |  | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `PartnerName` | nvarchar(200) | لا |  | اسم الشريك وقت التسجيل (نسخة للعرض). |
| `PartnerKind` | nvarchar(20) | لا |  | نوع الشريك وقت التسجيل: موزع أو وكيل. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `Name` | nvarchar(150) | لا |  | الاسم الظاهر للمستخدمين. |
| `StartDate` | date | لا |  | أول يوم في الحملة. |
| `EndDate` | date | لا |  | آخر يوم في الحملة؛ تكلفتها تُوزَّع على أيامها في ربحية الشريك. |
| `Cost` | decimal(18,2) | لا |  | التكلفة المحمّلة على ربحية الشريك. |
| `Description` | nvarchar(500) | نعم |  | وصف تفصيلي اختياري. |
| `RecordedByName` | nvarchar(200) | لا |  | اسم من سجّل المستند (نسخة للعرض). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Campaigns_Period`: `([EndDate]>=[StartDate] AND [Cost]>=(0))`
- فهرس فريد `IX_Campaigns_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Campaigns_PartnerId_StartDate` على (PartnerId, StartDate)

### `dist.OrderLines`

سطر صنف في طلبية شريك بسعره وخصمه التجاري وضريبته. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `OrderId` | uniqueidentifier | لا | FK → dist.Orders | طلبية الشريك المرتبطة بالسجل. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Category` | nvarchar(100) | لا |  | الفئة (مجموعة الأصناف أو نوع البند). |
| `Unit` | nvarchar(30) | لا |  | وحدة البيع (كرتون، حبة، كيس...). |
| `Quantity` | decimal(18,3) | لا |  | الكمية بوحدة الصنف. |
| `ListPrice` | decimal(18,4) | لا |  | سعر الوحدة من قائمة الأسعار الافتراضية قبل الخصم التجاري. |
| `Gross` | decimal(18,4) | لا |  | إجمالي السطر قبل الخصم (الكمية × سعر القائمة). |
| `TradeDiscount` | decimal(18,4) | لا |  | قيمة الخصم التجاري على السطر بنسبة عقد الشريك. |
| `Net` | decimal(18,4) | لا |  | الصافي بعد الخصم التجاري وقبل الضريبة. |
| `TaxRate` | decimal(18,4) | لا |  | نسبة الضريبة المئوية المطبّقة وقت العملية. |
| `Tax` | decimal(18,4) | لا |  | قيمة الضريبة على صافي السطر. |
| `LineTotal` | decimal(18,4) | لا |  | إجمالي السطر شاملاً الضريبة. |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة المثبّتة لحظة الطلبية (BR-15). |
| `CostAmount` | decimal(18,4) | لا |  | تكلفة البضاعة (الكمية × تكلفة الوحدة) لحساب مجمل الربح. |
| `ReturnedQuantity` | decimal(18,3) | لا |  | ما أُرجع من كمية السطر حتى الآن؛ لا يتجاوز الكمية المسحوبة. |

- قيد `CK_OrderLines_Quantity`: `([Quantity]>(0))`
- قيد `CK_OrderLines_ReturnedQuantity`: `([ReturnedQuantity]>=(0) AND [ReturnedQuantity]<=[Quantity])`
- فهرس `IX_OrderLines_OrderId` على (OrderId)
- فهرس `IX_OrderLines_ProductId` على (ProductId)

### `dist.Orders`

طلبية موزع أو وكيل (FR-15): تُسعَّر بقائمة الأسعار، ويُخصم منها الخصم التجاري المتفق عليه، وتُصرف من مستودع الفرع. الآجل بأجل الشريك، وتجاوز حده الائتماني يوقفها حتى الاعتماد. ترحيلها يرفع حدثاً يحمّلها محرك الربحية بتكاليفها. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | نعم |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `PartnerId` | uniqueidentifier | لا |  | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `PartnerCode` | nvarchar(20) | لا |  | رمز الشريك وقت الطلبية (نسخة للعرض). |
| `PartnerName` | nvarchar(200) | لا |  | اسم الشريك وقت التسجيل (نسخة للعرض). |
| `PartnerKind` | nvarchar(20) | لا |  | Distributor أو Agent. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `IncentiveTiers` | nvarchar(300) | لا |  | شرائح الحافز السارية وقت الطلبية بصيغة «الحد:النسبة» مفصولة بفواصل منقوطة، تُحفظ لتبقى الربحية التاريخية ثابتة إن تغيّر العقد. |
| `WarehouseId` | uniqueidentifier | لا |  | المستودع المرتبط بالسجل. |
| `OrderDate` | date | لا |  | تاريخ الطلبية. |
| `DueDate` | date | لا |  | تاريخ الاستحقاق بحسب أجل السداد. |
| `TermDays` | int | لا |  | أجل السداد بالأيام كما كان في العقد وقت الطلبية. |
| `TradeDiscountPercent` | decimal(18,2) | لا |  | نسبة الخصم التجاري المطبّقة وقت الطلبية. |
| `Gross` | decimal(18,2) | لا |  | إجمالي الطلبية قبل الخصم. |
| `TradeDiscount` | decimal(18,2) | لا |  | إجمالي الخصم التجاري. |
| `Net` | decimal(18,2) | لا |  | الصافي بعد الخصم التجاري وقبل الضريبة. |
| `Tax` | decimal(18,2) | لا |  | إجمالي الضريبة. |
| `Total` | decimal(18,2) | لا |  | الإجمالي شاملاً الضريبة بعد الخصومات. |
| `Cost` | decimal(18,2) | لا |  | التكلفة المحمّلة على ربحية الشريك. |
| `Paid` | decimal(18,2) | لا |  | ما سُدّد من الطلبية بسندات القبض. |
| `Returned` | decimal(18,2) | لا |  | قيمة ما أُرجع من الطلبية. |
| `Balance` | decimal(18,2) | لا |  | المستحق على الشريك من الطلبية (قد يكون سالباً = رصيد دائن له بعد مرتجع لطلبية مسددة). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: PendingApproval = تتجاوز الحد الائتماني للشريك: بلا رقم ولا صرف حتى يُعتمد (BR…، Posted = مرحّلة برقم رسمي وصُرفت من المستودع: لا تُعدَّل ولا تُحذف (B…، Rejected، Cancelled. |
| `ExposureAtCreation` | decimal(18,2) | لا |  | الانكشاف الائتماني عند الإنشاء: رصيد الشريك المفتوح + إجمالي هذه الطلبية، يُقارن بالحد الائتماني. |
| `RecordedById` | uniqueidentifier | لا |  | المستخدم الذي سجّل الطلبية. |
| `RecordedByName` | nvarchar(200) | لا |  | اسم من سجّل المستند (نسخة للعرض). |
| `PostedAtUtc` | datetime2(7) | نعم |  | وقت الترحيل (UTC)؛ بعده لا يُعدَّل المستند. |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `Notes` | nvarchar(500) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |
| `ExpectedNetProfit` | decimal(18,2) | نعم |  | صافي الربح المتوقع لحظة الإدخال (بالمحرك نفسه قبل التوريد). سالب = طلبية خاسرة أُوقفت لقرار الإدارة. |

- قيد `CK_Orders_Amounts`: `([Gross]>=(0) AND [TradeDiscount]>=(0) AND [Tax]>=(0) AND [Total]>=(0) AND [Paid]>=(0))`
- قيد `CK_Orders_Status`: `([Status]=N'Cancelled' OR [Status]=N'Rejected' OR [Status]=N'Posted' OR [Status]=N'PendingApproval')`
- فهرس فريد `IX_Orders_CompanyId_Number` على (CompanyId, Number) حيث `([Number] IS NOT NULL)`
- فهرس `IX_Orders_CompanyId_OrderDate` على (CompanyId, OrderDate)
- فهرس `IX_Orders_PartnerId_Status_Balance` على (PartnerId, Status, Balance)

### `dist.ReceiptAllocations`

توزيع سند قبض الشريك على طلبياته المفتوحة (الأقدم استحقاقاً أولاً). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `ReceiptId` | uniqueidentifier | لا | FK → dist.Receipts | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول dist.Receipts. |
| `OrderId` | uniqueidentifier | لا |  | طلبية الشريك المرتبطة بالسجل. |
| `OrderNumber` | nvarchar(40) | لا |  | رقم الطلبية التي سُدّد عليها المبلغ (نسخة للعرض). |
| `Amount` | decimal(18,2) | لا |  | المبلغ بالعملة المحلية. |

- قيد `CK_ReceiptAllocations_Amount`: `([Amount]>(0))`
- فهرس `IX_ReceiptAllocations_OrderId` على (OrderId)
- فهرس `IX_ReceiptAllocations_ReceiptId` على (ReceiptId)

### `dist.Receipts`

سند قبض من شريك موزَّع على طلبياته بمطابقة كاملة (BR-08)، والأقدم استحقاقاً أولاً افتراضياً. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `PartnerId` | uniqueidentifier | لا |  | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `PartnerName` | nvarchar(200) | لا |  | اسم الشريك وقت التسجيل (نسخة للعرض). |
| `ReceiptDate` | date | لا |  | تاريخ استلام المبلغ. |
| `Amount` | decimal(18,2) | لا |  | المبلغ بالعملة المحلية. |
| `Method` | nvarchar(20) | لا |  | Cash أو Cheque أو BankTransfer. |
| `Reference` | nvarchar(60) | نعم |  | مرجع خارجي اختياري (رقم حوالة أو شيك أو مستند مرتبط). |
| `RecordedByName` | nvarchar(200) | لا |  | اسم من سجّل المستند (نسخة للعرض). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Receipts_Amount`: `([Amount]>(0))`
- فهرس فريد `IX_Receipts_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Receipts_PartnerId_ReceiptDate` على (PartnerId, ReceiptDate)

### `dist.ReturnLines`

سطر صنف مُرجع من طلبية شريك، مع حالته (سليم يعود للمخزون أو تالف). — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `ReturnId` | uniqueidentifier | لا | FK → dist.Returns | مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول dist.Returns. |
| `ProductId` | uniqueidentifier | لا |  | الصنف المرتبط بالسطر. |
| `ProductCode` | nvarchar(30) | لا |  | رمز الصنف وقت التسجيل (نسخة للعرض والبحث). |
| `ProductName` | nvarchar(200) | لا |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Quantity` | decimal(18,3) | لا |  | الكمية بوحدة الصنف. |
| `Sound` | bit | لا |  | سليم يعود للمستودع، أو تالف لا يعود (يبقى أثره في الربحية). |
| `Net` | decimal(18,2) | لا |  | الصافي بعد الخصم التجاري وقبل الضريبة. |
| `Total` | decimal(18,2) | لا |  | الإجمالي شاملاً الضريبة بعد الخصومات. |
| `UnitCost` | decimal(18,4) | لا |  | تكلفة الوحدة وقت العملية (متوسط التكلفة)، تُحفظ لتبقى الربحية التاريخية ثابتة. |
| `CostAmount` | decimal(18,2) | لا |  | تكلفة البضاعة (الكمية × تكلفة الوحدة) لحساب مجمل الربح. |

- قيد `CK_ReturnLines_Quantity`: `([Quantity]>(0))`
- فهرس `IX_ReturnLines_ReturnId` على (ReturnId)

### `dist.Returns`

مرتجع شريك مرتبط بطلبيته الأصلية (FR-12 للقناة): يُسعَّر بصافي الطلبية الأصلي (BR-15)، يُخفّض المستحق، والسليم منه يعود للمستودع. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `PartnerId` | uniqueidentifier | لا |  | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `PartnerName` | nvarchar(200) | لا |  | اسم الشريك وقت التسجيل (نسخة للعرض). |
| `OrderId` | uniqueidentifier | لا |  | طلبية الشريك المرتبطة بالسجل. |
| `OrderNumber` | nvarchar(40) | لا |  | رقم الطلبية الأصلية (نسخة للعرض). |
| `ReturnDate` | date | لا |  | تاريخ المرتجع. |
| `Reason` | nvarchar(300) | لا |  | سبب الإجراء كما كتبه المستخدم؛ إلزامي في الإجراءات الحساسة. |
| `Net` | decimal(18,2) | لا |  | الصافي بعد الخصم التجاري وقبل الضريبة. |
| `Total` | decimal(18,2) | لا |  | الإجمالي شاملاً الضريبة بعد الخصومات. |
| `Cost` | decimal(18,2) | لا |  | التكلفة المحمّلة على ربحية الشريك. |
| `RecordedByName` | nvarchar(200) | لا |  | اسم من سجّل المستند (نسخة للعرض). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- فهرس فريد `IX_Returns_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Returns_OrderId` على (OrderId)

### `dist.Shipments`

شحنة نقل لطلبية أو أكثر لنفس الشريك: تكلفتها (النقل والتحميل والتفريغ) تُحمَّل على الطلبيات التي نقلتها. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Number` | nvarchar(40) | لا |  | رقم المستند المتسلسل بحسب نوعه وفرعه وسنته (مثل INV-HQ-2026-000123)؛ لا يتكرر ولا يُعاد استخدامه. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `PartnerId` | uniqueidentifier | لا |  | الشريك (الموزع أو الوكيل) المرتبط بالسجل. |
| `PartnerName` | nvarchar(200) | لا |  | اسم الشريك وقت التسجيل (نسخة للعرض). |
| `PartnerKind` | nvarchar(20) | لا |  | نوع الشريك وقت التسجيل: موزع أو وكيل. |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `ShipDate` | date | لا |  | تاريخ الشحن. |
| `Carrier` | nvarchar(120) | لا |  | الناقل أو شركة الشحن. |
| `Cost` | decimal(18,2) | لا |  | التكلفة المحمّلة على ربحية الشريك. |
| `OrderIds` | nvarchar(2000) | لا |  | أرقام الطلبيات المنقولة ومعرّفاتها (مفصولة بفاصلة). |
| `OrderNumbers` | nvarchar(1000) | لا |  | أرقام الطلبيات المشحونة مفصولة بفواصل. |
| `Notes` | nvarchar(300) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `RecordedByName` | nvarchar(200) | لا |  | اسم من سجّل المستند (نسخة للعرض). |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_Shipments_Cost`: `([Cost]>=(0))`
- فهرس فريد `IX_Shipments_CompanyId_Number` على (CompanyId, Number)
- فهرس `IX_Shipments_PartnerId_ShipDate` على (PartnerId, ShipDate)

### `dist.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 3

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `dist.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-profit"></a>

## `profit`

الربحية: قيود ربح كل عملية بتكاليفها، ومعاملات التكلفة، وتكلفة الائتمان، والإنذارات، والتنبؤ والتوصيات.

### `profit.CostParameters`

نسخة معامل سارية في فترة: من تاريخ، وحتى (اختياري). النسخ لا تُحذف ولا تتداخل. — عدد السطور الحالي: 16

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Key` | nvarchar(60) | لا |  | المفتاح الفريد للإعداد. |
| `Value` | decimal(18,4) | لا |  | القيمة. |
| `EffectiveFrom` | date | لا |  | بداية سريان القيمة؛ التغيير لا يمس ربحية ما قبله. |
| `EffectiveTo` | date | نعم |  | نهاية السريان؛ فارغ يعني القيمة الحالية. |
| `SetByName` | nvarchar(200) | لا |  | اسم من حدد القيمة. |
| `Note` | nvarchar(300) | نعم |  | سبب التغيير. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_CostParameters_Period`: `([EffectiveTo] IS NULL OR [EffectiveTo]>=[EffectiveFrom])`
- فهرس فريد `IX_CostParameters_CompanyId_Key_EffectiveFrom` على (CompanyId, Key, EffectiveFrom)

### `profit.CreditAccruals`

حالة تحميل تكلفة التأخر لمستند آجل: حتى أي يوم حُمّلت، وكم مجموعها. التحميل الليلي يبدأ من هنا (فلا يتكرر يوم)، والتحصيل يستثني الأيام المحمّلة سلفاً من تصحيحه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `DocumentId` | uniqueidentifier | لا |  | الفاتورة أو الطلبية المتأخرة التي تُستحق عليها تكلفة التمويل. |
| `DueDate` | date | لا |  | تاريخ الاستحقاق بحسب أجل السداد. |
| `AccruedThrough` | date | لا |  | آخر يوم احتُسبت تكلفته؛ الاستحقاق الليلي يكمل منه. |
| `Accrued` | decimal(18,4) | لا |  | إجمالي تكلفة الائتمان المستحقة حتى الآن. |

- فهرس فريد `IX_CreditAccruals_DocumentId` على (DocumentId)

### `profit.Forecasts`

نتيجة تنبؤ محفوظة لمركز ربحية (UC-34 الخطوة 6): حالته وتقديره ومؤشراته وأسباب تراجعه، والسلسلة الأسبوعية التي بُني عليها. كل تشغيل يحفظ نسخة جديدة ويعلّم السابقة «غير الأخيرة»، فيبقى تاريخ التنبؤات للمقارنة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `CenterKind` | nvarchar(12) | لا |  | Direct (مندوب) أو Distributor أو Agent. |
| `CenterId` | uniqueidentifier | لا |  | مركز الربحية المتنبأ له (مندوب، عميل، شريك...). |
| `CenterName` | nvarchar(200) | لا |  | اسم المركز (نسخة للعرض). |
| `AnalysisFrom` | date | لا |  | بداية فترة التحليل. |
| `AnalysisTo` | date | لا |  | نهاية فترة التحليل. |
| `HorizonDays` | int | لا |  | أفق التنبؤ بالأيام. |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: AtRisk = صافي الربح المتوقع في فترة التنبؤ سالب: يُنذَر به وتُقترح له…، Declining = موجب لكنه يتراجع بوضوح.، Stable، Improving، InsufficientData = لم تكتمل فترة التحليل للطرف: يؤجَّل تنبؤه.. |
| `PeriodNetProfit` | decimal(18,2) | لا |  | صافي الربح الفعلي في فترة التحليل. |
| `WeeklyAverage` | decimal(18,2) | لا |  | متوسط صافي الربح الأسبوعي. |
| `SlopePerWeek` | decimal(18,2) | لا |  | ميل الاتجاه: تغيّر صافي الربح أسبوعياً (انحدار خطي)؛ السالب تراجع. |
| `ForecastNetProfit` | decimal(18,2) | لا |  | صافي الربح المتوقع في نهاية الأفق. |
| `PrimaryCause` | nvarchar(20) | لا |  | السبب الرئيسي للتراجع. القيم المسموحة: None، Volume، Mix = مزيج المنتجات: هبوط الهامش المجمل.، RouteCost = تكلفة المسار والخدمة نسبةً من المبيعات.، Credit = الائتمان: بطء التحصيل وارتفاع تكلفة التمويل.، Returns. |
| `Causes` | nvarchar(2000) | لا |  | الأسباب بلغة المدير، سطراً سطراً. |
| `SeriesJson` | nvarchar(max) | لا |  | السلسلة الأسبوعية (JSON) للرسم. |
| `IndicatorsJson` | nvarchar(max) | لا |  | مؤشرات التحليل التفصيلية بصيغة JSON (الهامش والتكاليف والائتمان أسبوعاً بأسبوع). |
| `IsLatest` | bit | لا |  | آخر تنبؤ لهذا المركز؛ الأقدم يبقى للتاريخ. |
| `Alerted` | bit | لا |  | هل أُرسل إنذار بهذا التنبؤ (لمنع تكراره)؟ |
| `RunAtUtc` | datetime2(7) | لا |  | وقت تشغيل التنبؤ (UTC). |
| `DaysToLoss` | int | نعم |  | بعد كم يوماً يتحول إلى خسارة صافية إن استمر النمط (0 = خاسر الآن). |
| `Pattern` | nvarchar(500) | نعم |  | النمط الخفي: مبيعات تتصاعد ظاهرياً والربحية تتآكل من تحتها. |

- قيد `CK_Forecasts_PrimaryCause`: `([PrimaryCause]=N'Returns' OR [PrimaryCause]=N'Credit' OR [PrimaryCause]=N'RouteCost' OR [PrimaryCause]=N'Mix' OR [PrimaryCause]=N'Volume' OR [PrimaryCause]=N'None')`
- قيد `CK_Forecasts_Status`: `([Status]=N'InsufficientData' OR [Status]=N'Improving' OR [Status]=N'Stable' OR [Status]=N'Declining' OR [Status]=N'AtRisk')`
- فهرس `IX_Forecasts_CompanyId_IsLatest_CenterId` على (CompanyId, IsLatest, CenterId)

### `profit.ProfitAlerts`

إنذار فوري (FR-30، BR-18): فاتورة رُحّلت وصافي ربحها سالب. يُشعَر به مدير المبيعات والمدير المالي لحظتها، ويبقى في سجل الإنذارات بأسبابه حتى يُطّلع عليه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب السجل (معرّف المستخدم). |
| `RepName` | nvarchar(200) | لا |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `CustomerName` | nvarchar(200) | لا |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `InvoiceId` | uniqueidentifier | لا |  | الفاتورة المرتبطة بالسجل. |
| `InvoiceNumber` | nvarchar(40) | لا |  | رقم الفاتورة المرتبطة (نسخة للعرض). |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `NetSales` | decimal(18,2) | لا |  | صافي مبيعات العملية الخاسرة. |
| `NetProfit` | decimal(18,2) | لا |  | صافي الربح (سالب) للعملية. |
| `Reasons` | nvarchar(600) | لا |  | أسباب الخسارة مفصولة بفواصل منقوطة. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `AcknowledgedAtUtc` | datetime2(7) | نعم |  | وقت الاطلاع على التنبيه (UTC)؛ فارغ يعني لم يُطّلع عليه بعد. |
| `AcknowledgedByName` | nvarchar(200) | نعم |  | اسم من اطّلع على الإنذار. |

- فهرس `IX_ProfitAlerts_CompanyId_AcknowledgedAtUtc` على (CompanyId, AcknowledgedAtUtc)
- فهرس فريد `IX_ProfitAlerts_InvoiceId` على (InvoiceId)

### `profit.ProfitEntries`

قيد ربحية (FR-24): مكوّن واحد من عملية واحدة، بقيمة موقّعة (الإيراد موجب والتكلفة سالبة)، مرتبط بالعملية التي سببته وبنسخ المعاملات التي احتُسب بها وأساس احتسابه (BR-16). سجل إضافة فقط: التصحيح قيد جديد معاكس، فيبقى أثر كل قرار قابلاً للتتبع. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `RepId` | uniqueidentifier | نعم |  | المندوب صاحب العملية (فارغ لعمليات قناة الشركاء). |
| `RepName` | nvarchar(200) | نعم |  | اسم المندوب وقت التسجيل، يُحفظ نسخةً للعرض والتقارير دون الرجوع إلى وحدة الهوية. |
| `CustomerId` | uniqueidentifier | نعم |  | العميل المرتبط بالسجل. |
| `CustomerName` | nvarchar(200) | نعم |  | اسم العميل وقت التسجيل (نسخة للعرض). |
| `TerritoryId` | uniqueidentifier | نعم |  | المنطقة البيعية المرتبطة بالسجل. |
| `ProductId` | uniqueidentifier | نعم |  | الصنف المرتبط بالسطر. |
| `ProductName` | nvarchar(200) | نعم |  | اسم الصنف وقت التسجيل (نسخة للعرض). |
| `Category` | nvarchar(100) | نعم |  | الفئة (مجموعة الأصناف أو نوع البند). |
| `Date` | date | لا |  | تاريخ العملية (بلا وقت). |
| `Source` | nvarchar(20) | لا |  | نوع المستند مصدر القيد. القيم المسموحة: Invoice، Return، Visit، Trip، PartnerOrder، PartnerReturn، Shipment، Promotion، Collection = فرق تكلفة الائتمان الفعلية عند التحصيل (مدة الدين الحقيقية م…، CreditNote = إشعار دائن على فاتورة مرحّلة: تخفيض صافي مبيعاتها وعكس عمولت…. |
| `SourceId` | uniqueidentifier | لا |  | معرّف المستند المصدر (فاتورة، مرتجع، طلبية...) الذي نشأ عنه السجل. |
| `SourceNumber` | nvarchar(40) | لا |  | رقم المستند المصدر (نسخة للعرض). |
| `VisitId` | uniqueidentifier | نعم |  | الزيارة التي وقع خلالها السجل. |
| `TripId` | uniqueidentifier | نعم |  | الرحلة الميدانية التي وقع خلالها السجل. |
| `Component` | nvarchar(20) | لا |  | مكوّن الربح الذي يمثله القيد (مبيعات، بضاعة، وقود...). القيم المسموحة: GrossSales، Discount، ReturnedSales، Cogs، ReturnedCogs، Fuel، Depreciation، TimeCost، CreditCost، FixedCost، StructuralShare، Commission، FieldEstimate = تقدير الحصة الميدانية لحظة البيع؛ يُعكس عند إقفال الرحلة ويح…، TradeDiscount = الخصم التجاري المتفق عليه من قيمة كل طلبية (يُخفّض صافي المب…، Incentive = الحوافز الكمية حسب الشريحة التي يبلغها حجم مسحوبات الشهر.، Transport = النقل والشحن والتفريغ: تكلفة كل شحنة على الطلبيات التي نقلته…، Promotion = الحملات الترويجية في منطقة الشريك، موزعة على أيام الحملة.، ManagementShare = حصة مدير المبيعات من تكلفة المندوب اليومية.، RegionSupport = تكاليف الدعم التشغيلي للمنطقة (مكتب ومستودع وخدمات) لكل مندو…. |
| `Amount` | decimal(18,2) | لا |  | المبلغ بالعملة المحلية. |
| `Quantity` | decimal(18,3) | لا |  | الكمية بوحدة الصنف. |
| `Basis` | nvarchar(400) | نعم |  | كيف احتُسب القيد بالأرقام (مثل: 12 كم × 12 لتر/100 كم × 1,200). |
| `ParameterRefs` | nvarchar(200) | نعم |  | معرّفات نسخ المعاملات المستخدمة (BR-16). |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `IsEstimate` | bit | لا |  | قيمة تقديرية لا فعلية: تقدير الحصة الميدانية لحظة البيع (يُعكس عند إقفال الرحلة)، أو وقود ووقت يوم بلا بيانات تتبع. التقارير تُظهر نسبة التقديري صراحة، فلا يُقدَّم رقم مقدّر على أنه فعلي. |
| `Channel` | nvarchar(12) | لا |  | Channels: مباشر أو موزع أو وكيل. |
| `PartnerId` | uniqueidentifier | نعم |  | الموزع أو الوكيل صاحب العملية (مركز ربحيته، FR-26). |
| `PartnerName` | nvarchar(200) | نعم |  | اسم الشريك وقت التسجيل (نسخة للعرض). |

- قيد `CK_ProfitEntries_Component`: `([Component]=N'RegionSupport' OR [Component]=N'ManagementShare' OR [Component]=N'Promotion' OR [Component]=N'Transport' OR [Component]=N'Incentive' OR [Component]=N'TradeDiscount' OR [Component]=N'FieldEstimate' OR [Component]=N'Commission' OR [Component]=N'StructuralShare' OR [Component]=N'FixedCost' OR [Component]=N'CreditCost' OR [Component]=N'TimeCost' OR [Component]=N'Depreciation' OR [Component]=N'Fuel' OR [Component]=N'ReturnedCogs' OR [Component]=N'Cogs' OR [Component]=N'ReturnedSales' OR [Component]=N'Discount' OR [Component]=N'GrossSales')`
- قيد `CK_ProfitEntries_Source`: `([Source]=N'CreditNote' OR [Source]=N'Collection' OR [Source]=N'Promotion' OR [Source]=N'Shipment' OR [Source]=N'PartnerReturn' OR [Source]=N'PartnerOrder' OR [Source]=N'Trip' OR [Source]=N'Visit' OR [Source]=N'Return' OR [Source]=N'Invoice')`
- فهرس `IX_ProfitEntries_CompanyId_Date` على (CompanyId, Date)
- فهرس `IX_ProfitEntries_PartnerId_Date` على (PartnerId, Date)
- فهرس `IX_ProfitEntries_RepId_Date` على (RepId, Date)
- فهرس `IX_ProfitEntries_SourceId` على (SourceId)
- فهرس `IX_ProfitEntries_TripId` على (TripId)
- فهرس `IX_ProfitEntries_VisitId` على (VisitId)

### `profit.ProfitPostings`

علامة «عولجت العملية» (فاتورة أو مرتجع أو رحلة): تجعل معالجة الحدث متساوية الأثر، فإعادة تشغيل الـ Outbox أو الاحتساب الأولي للتاريخ لا تكرر القيود. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Kind` | nvarchar(10) | لا |  | نوع السجل. |
| `SourceId` | uniqueidentifier | لا |  | معرّف المستند المصدر (فاتورة، مرتجع، طلبية...) الذي نشأ عنه السجل. |
| `PostedAtUtc` | datetime2(7) | لا |  | وقت الترحيل (UTC)؛ بعده لا يُعدَّل المستند. |

- فهرس فريد `IX_ProfitPostings_Kind_SourceId` على (Kind, SourceId)

### `profit.Recommendations`

توصية وقائية لطرف متراجع (FR-31 / UC-35): الإجراء ومعطياته وأثره المتوقع وسببه. لا تُطبَّق إلا بعد اعتمادها: يقبلها مدير المبيعات فتُرفع للاعتماد، وعند الاعتماد النهائي تُطبَّق في الوحدة المعنية ويُسجَّل أثرها. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `TeamId` | uniqueidentifier | نعم |  | فريق المبيعات الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات المشرف. |
| `ForecastId` | uniqueidentifier | لا |  | التنبؤ الذي نشأت عنه التوصية. |
| `CenterKind` | nvarchar(12) | لا |  | نوع مركز الربحية (مندوب، عميل، شريك...). |
| `CenterId` | uniqueidentifier | لا |  | المركز المعني. |
| `CenterName` | nvarchar(200) | لا |  | اسم المركز (نسخة للعرض). |
| `Action` | nvarchar(20) | لا |  | الإجراء المنفّذ. القيم المسموحة: RouteAdjustment = تعديل المسار: تخفيف زيارة العملاء الخاسرين (خطة الأسبوع القا…، StrategicQuota = حصص الأصناف الاستراتيجية: هدف الشهر القادم بمزيج أعلى هامشاً…، CreditFreeze = تجميد البيع الآجل للعملاء المتأخرين (أو للشريك).، TermsReview = مراجعة الخصم التجاري للشريك إلى حد يُبقي هامشاً صافياً بعد ت…. |
| `Cause` | nvarchar(20) | لا |  | سبب التراجع الذي تعالجه التوصية. القيم المسموحة: None، Volume، Mix = مزيج المنتجات: هبوط الهامش المجمل.، RouteCost = تكلفة المسار والخدمة نسبةً من المبيعات.، Credit = الائتمان: بطء التحصيل وارتفاع تكلفة التمويل.، Returns. |
| `Title` | nvarchar(200) | لا |  | العنوان المختصر الظاهر في القوائم. |
| `Rationale` | nvarchar(2000) | لا |  | المبرر بالأرقام. |
| `ExpectedMonthlyImpact` | decimal(18,2) | لا |  | الأثر الشهري المتوقع على صافي الربح (ريال). |
| `ParametersJson` | nvarchar(max) | لا |  | معطيات الإجراء (JSON): العملاء المستبعدون أو المجمَّدون، أو مزيج الهدف المقترح. |
| `Status` | nvarchar(12) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Proposed = اقترحها المحرك وتنتظر مراجعة مدير المبيعات.، Submitted = قبلها مدير المبيعات ورُفعت لدورة الاعتماد.، Applied = اعتُمدت وطُبّقت في الوحدة المعنية.، Dismissed = رفضها مدير المبيعات بسبب.، Rejected = رفضها المعتمِد فعادت بلا تطبيق.. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `ReviewedByName` | nvarchar(200) | نعم |  | اسم المراجع (نسخة للعرض). |
| `ReviewedAtUtc` | datetime2(7) | نعم |  | وقت المراجعة (UTC). |
| `DismissReason` | nvarchar(500) | نعم |  | سبب الاستبعاد إن رُفضت. |
| `DecidedByName` | nvarchar(200) | نعم |  | اسم صاحب القرار بالاعتماد أو الرفض (نسخة للعرض). |
| `DecidedAtUtc` | datetime2(7) | نعم |  | وقت اتخاذ القرار بالاعتماد أو الرفض (UTC). |
| `DecisionNote` | nvarchar(500) | نعم |  | ملاحظة صاحب القرار أو سبب الرفض. |
| `AppliedResult` | nvarchar(500) | نعم |  | ما نُفّذ فعلاً عند التطبيق. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_Recommendations_Action`: `([Action]=N'TermsReview' OR [Action]=N'CreditFreeze' OR [Action]=N'StrategicQuota' OR [Action]=N'RouteAdjustment')`
- قيد `CK_Recommendations_Cause`: `([Cause]=N'Returns' OR [Cause]=N'Credit' OR [Cause]=N'RouteCost' OR [Cause]=N'Mix' OR [Cause]=N'Volume' OR [Cause]=N'None')`
- قيد `CK_Recommendations_Status`: `([Status]=N'Rejected' OR [Status]=N'Dismissed' OR [Status]=N'Applied' OR [Status]=N'Submitted' OR [Status]=N'Proposed')`
- فهرس `IX_Recommendations_CenterId_Action` على (CenterId, Action)
- فهرس `IX_Recommendations_CompanyId_Status` على (CompanyId, Status)

### `profit.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 6

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `profit.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`

<a id="schema-erp"></a>

## `erp`

التكامل مع نظام ERP: دفعات تصدير القيود المحاسبية، وعملاء الـ API الخارجيون بمفاتيحهم المجزأة.

### `erp.ApiClients`

عميل API خارجي (نظام ERP أو غيره) يتبادل البيانات مع المنصة بمفتاح خاص به (FR-42). المفتاح يظهر مرة واحدة عند إصداره ولا يُخزَّن إلا بصمته (SHA-256)؛ يُعرف في الشاشات بمقدمته فقط. تدويره يُبطل السابق فوراً، والإلغاء نهائي بسببه، ولكل عميل نطاقات محددة ومدة صلاحية اختيارية. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Name` | nvarchar(100) | لا |  | الاسم الظاهر للمستخدمين. |
| `Notes` | nvarchar(300) | نعم |  | ملاحظات حرة يكتبها المستخدم. |
| `KeyPrefix` | varchar(8) | لا |  | مقدمة المفتاح الظاهرة (للتعرف عليه والبحث عنه)، لا تكفي وحدها للدخول. |
| `SecretHash` | varchar(64) | لا |  | بصمة المفتاح كاملاً؛ اسمها يجعل سجل التدقيق يخفي قيمتها. |
| `Scopes` | varchar(200) | لا |  | النطاقات الممنوحة مفصولة بفاصلة. |
| `Status` | nvarchar(10) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Active، Revoked. |
| `ExpiresAtUtc` | datetime2(7) | نعم |  | وقت انتهاء الصلاحية (UTC). |
| `CreatedByName` | nvarchar(200) | لا |  | اسم من أنشأ العميل (نسخة للعرض). |
| `KeyIssuedAtUtc` | datetime2(7) | نعم |  | وقت إصدار المفتاح الحالي (UTC)؛ يتغير عند التدوير. |
| `LastUsedAtUtc` | datetime2(7) | نعم |  | آخر استخدام ناجح للمفتاح (UTC). |
| `LastUsedIp` | varchar(45) | نعم |  | عنوان IP لآخر استخدام. |
| `UsageCount` | bigint | لا |  | عدد الطلبات الناجحة بهذا المفتاح. |
| `RevokedAtUtc` | datetime2(7) | نعم |  | وقت إلغاء العميل (UTC)؛ بعده يُرفض مفتاحه. |
| `RevokedByName` | nvarchar(200) | نعم |  | اسم من ألغى العميل. |
| `RevokeReason` | nvarchar(300) | نعم |  | سبب الإلغاء. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `CreatedBy` | uniqueidentifier | نعم |  | المستخدم الذي أنشأ السجل، يملؤه النظام آلياً. |
| `ModifiedAtUtc` | datetime2(7) | نعم |  | وقت آخر تعديل (UTC)، يملؤه النظام آلياً. |
| `ModifiedBy` | uniqueidentifier | نعم |  | المستخدم صاحب آخر تعديل، يملؤه النظام آلياً. |
| `IsDeleted` | bit | لا |  | حذف منطقي: السجل المحذوف يُخفى من كل الاستعلامات ويبقى للتاريخ والتدقيق. |
| `DeletedAtUtc` | datetime2(7) | نعم |  | وقت الحذف المنطقي (UTC). |
| `DeletedBy` | uniqueidentifier | نعم |  | المستخدم الذي حذف السجل منطقياً. |

- قيد `CK_ApiClients_Status`: `([Status]=N'Revoked' OR [Status]=N'Active')`
- فهرس `IX_ApiClients_CompanyId_Status` على (CompanyId, Status)
- فهرس فريد `IX_ApiClients_KeyPrefix` على (KeyPrefix)

### `erp.ExportBatches`

دفعة تصدير يوم عمل لفرع إلى ERP (FR-42، BR-21): معرّفها ثابت لكل (فرع، يوم)، فإعادة إرسالها بعد انقطاع يعيد النتيجة نفسها ولا تُرحَّل مرتين. تُحفظ أسطرها كما أُرسلت، فيُعرف دائماً ما صُدّر وبأي قيمة. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `BranchId` | uniqueidentifier | لا |  | الفرع الذي يتبعه السجل؛ يُستخدم في نطاق صلاحيات مدير الفرع. |
| `BranchCode` | nvarchar(20) | لا |  | رمز الفرع الذي تخصه الدفعة. |
| `BusinessDate` | date | لا |  | يوم العمل الذي تُصدَّر قيوده. |
| `Status` | nvarchar(12) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Pending = بُنيت ولم يؤكد ERP استلامها بعد (أو فشل الإرسال وتنتظر إعادة…، Posted = رحّلها ERP وأعاد مرجع قيده.، Rejected = رفضها ERP لسبب في محتواها (تحتاج تدخلاً، لا إعادة آلية).. |
| `Lines` | int | لا |  | عدد القيود في الدفعة. |
| `Invoices` | int | لا |  | عدد الفواتير المصدّرة. |
| `Receipts` | int | لا |  | عدد سندات القبض المصدّرة. |
| `Returns` | int | لا |  | عدد المرتجعات المصدّرة. |
| `InvoicesTotal` | decimal(18,2) | لا |  | إجمالي قيمة الفواتير المصدّرة. |
| `ReceiptsTotal` | decimal(18,2) | لا |  | إجمالي قيمة سندات القبض المصدّرة. |
| `ReturnsTotal` | decimal(18,2) | لا |  | إجمالي قيمة المرتجعات المصدّرة. |
| `LinesJson` | nvarchar(max) | لا |  | أسطر الدفعة كما أُرسلت (JSON). |
| `ErpReference` | nvarchar(60) | نعم |  | مرجع الدفعة في نظام ERP بعد قبولها. |
| `Error` | nvarchar(500) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت إنشاء السجل (UTC)، يملؤه النظام آلياً. |
| `LastAttemptAtUtc` | datetime2(7) | نعم |  | وقت آخر محاولة إرسال (UTC). |
| `PostedAtUtc` | datetime2(7) | نعم |  | وقت الترحيل (UTC)؛ بعده لا يُعدَّل المستند. |
| `RequestedByName` | nvarchar(200) | لا |  | اسم مقدم الطلب (نسخة للعرض). |
| `AcknowledgedBy` | nvarchar(100) | نعم |  | عميل الـ API الذي أكد استلامها بالسحب (فارغ إن رُحّلت بالدفع). |

- قيد `CK_ExportBatches_Status`: `([Status]=N'Rejected' OR [Status]=N'Posted' OR [Status]=N'Pending')`
- فهرس فريد `IX_ExportBatches_CompanyId_BranchId_BusinessDate` على (CompanyId, BranchId, BusinessDate)

### `erp.OutboundDocuments`

مستند صادر من المنصة إلى نظام شركة (ADR-0004): فاتورة، سند، مرتجع، حركة مخزون، مصروف... يُحفظ بحمولته كما ستُرسل وبصمتها، فيُعرف دائماً ما أُرسل بالضبط. معرّف المستند عندنا هو مفتاح منع التكرار هناك، فإعادة الإرسال بعد انقطاع لا تُرحِّل مرتين. الفشل المؤقت يُعاد بتأخير متزايد، والرفض لسبب في المحتوى يتوقف حتى يقرر المسؤول. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `TargetSystem` | varchar(20) | لا |  | نظام الشركة المستقبل. |
| `Path` | varchar(100) | لا |  | مسار المورد في عقد النظام المستقبل. |
| `DocumentType` | varchar(40) | لا |  | نوع المستند. |
| `DocumentId` | uniqueidentifier | لا |  | معرّف المستند عندنا، ومفتاح منع التكرار في نظام الشركة. |
| `DocumentNumber` | nvarchar(60) | لا |  | رقم المستند الرسمي. |
| `PayloadJson` | nvarchar(max) | لا |  | الحمولة كما تُرسل (JSON). |
| `PayloadSha256` | char(64) | لا |  | بصمة SHA-256 للحمولة: دليل على ما أُرسل بالضبط. |
| `Status` | nvarchar(12) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Pending = ينتظر الإرسال أو إعادة المحاولة في موعدها.، Accepted = قبله نظام الشركة وأعاد مرجعه.، Rejected = رفضه نظام الشركة لسبب في محتواه: لا إعادة آلية، يحتاج قرار ا…، Failed = استُنفدت المحاولات الآلية (النظام غير متاح طويلاً): يحتاج إع…. |
| `Attempts` | int | لا |  | عدد محاولات الإرسال منذ آخر إعادة يدوية. |
| `CreatedAtUtc` | datetime2(7) | لا |  | وقت دخول الطابور (UTC). |
| `NextAttemptAtUtc` | datetime2(7) | لا |  | موعد المحاولة التالية (UTC). |
| `LastAttemptAtUtc` | datetime2(7) | نعم |  | وقت آخر محاولة (UTC). |
| `AcceptedAtUtc` | datetime2(7) | نعم |  | وقت القبول (UTC). |
| `ExternalReference` | nvarchar(100) | نعم |  | مرجع المستند في نظام الشركة (رقم القيد مثلاً). |
| `LastError` | nvarchar(1000) | نعم |  | آخر خطأ أو سبب رفض. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |

- قيد `CK_OutboundDocuments_Attempts`: `([Attempts]>=(0) AND [Attempts]<=(12))`
- قيد `CK_OutboundDocuments_Status`: `([Status]=N'Failed' OR [Status]=N'Rejected' OR [Status]=N'Accepted' OR [Status]=N'Pending')`
- فهرس `IX_OutboundDocuments_CompanyId_Status_CreatedAtUtc` على (CompanyId, Status, CreatedAtUtc)
- فهرس `IX_OutboundDocuments_Due` على (NextAttemptAtUtc) حيث `([Status]=N'Pending')`
- فهرس فريد `IX_OutboundDocuments_TargetSystem_DocumentType_DocumentId` على (TargetSystem, DocumentType, DocumentId)

### `erp.SyncRecordErrors`

سجل وارد رفضت الوحدة المالكة تطبيقه، وسببه (مثل: عميل يشير إلى فرع لم يُزامَن بعد). يبقى ظاهراً للمسؤول، ويُعاد السجل نفسه تلقائياً في التشغيل التالي لأن نقطة المزامنة لا تتجاوزه. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `RunId` | uniqueidentifier | لا |  | التشغيل الذي وقع فيه الخطأ. |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Feed` | varchar(60) | لا |  | اسم مسار المزامنة. |
| `ExternalId` | varchar(64) | لا |  | معرّف السجل في نظام الشركة. |
| `Reason` | nvarchar(500) | لا |  | سبب الرفض بالعربية. |
| `SourceModifiedAtUtc` | datetime2(7) | لا |  | وقت تعديل السجل في المصدر (UTC). |
| `OccurredAtUtc` | datetime2(7) | لا |  | وقت تسجيل الخطأ (UTC). |

- فهرس `IX_SyncRecordErrors_CompanyId_Feed_OccurredAtUtc` على (CompanyId, Feed, OccurredAtUtc)
- فهرس `IX_SyncRecordErrors_RunId` على (RunId)

### `erp.SyncRuns`

سجل تشغيل مزامنة واحد بأعداده: ما جُلب وما أُضيف وما حُدّث وما عُطّل وما لم يتغير وما فشل، والمدة. هو دليل المسؤول على أن النسخة المحلية مطابقة لنظام الشركة، ومصدر لوحة حالة التكامل. — عدد السطور الحالي: 4

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Feed` | varchar(60) | لا |  | اسم مسار المزامنة. |
| `SourceSystem` | varchar(20) | لا |  | نظام الشركة المصدر. |
| `TriggeredBy` | nvarchar(100) | لا |  | من شغّله: المجدول، أو اسم المستخدم عند التشغيل اليدوي. |
| `StartedAtUtc` | datetime2(7) | لا |  | وقت البدء (UTC). |
| `FinishedAtUtc` | datetime2(7) | نعم |  | وقت الانتهاء (UTC). |
| `Status` | nvarchar(20) | لا |  | حالة السجل في دورة حياته. القيم المسموحة: Running = جارٍ الآن.، Succeeded = اكتمل وطُبِّقت كل السجلات.، CompletedWithErrors = اكتمل، لكن بعض السجلات رُفضت وستُعاد في التشغيل التالي.، Failed = توقف (نظام الشركة غير متاح مثلاً)، ولم تتقدم نقطة المزامنة.. |
| `SinceUtc` | datetime2(7) | نعم |  | بداية النافذة المطلوبة من المصدر (نقطة المزامنة ناقص التداخل)؛ فارغ = مزامنة كاملة. |
| `WatermarkAfterUtc` | datetime2(7) | نعم |  | نقطة المزامنة بعد التشغيل. |
| `Pages` | int | لا |  | عدد الصفحات المجلوبة. |
| `Fetched` | int | لا |  | عدد السجلات المجلوبة. |
| `Created` | int | لا |  | سجلات جديدة أُضيفت للنسخة المحلية. |
| `Updated` | int | لا |  | سجلات موجودة حُدّثت. |
| `Deactivated` | int | لا |  | سجلات عُطّلت لأنها عُطّلت في المصدر. |
| `Unchanged` | int | لا |  | سجلات وصلت ولم يتغير فيها شيء (إعادة نافذة التداخل غالباً). |
| `Failed` | int | لا |  | سجلات فشل تطبيقها (تفاصيلها في أخطاء المزامنة). |
| `Error` | nvarchar(1000) | نعم |  | سبب فشل التشغيل كله. |

- قيد `CK_SyncRuns_Counts`: `([Pages]>=(0) AND [Fetched]>=(0) AND [Created]>=(0) AND [Updated]>=(0) AND [Deactivated]>=(0) AND [Unchanged]>=(0) AND [Failed]>=(0))`
- قيد `CK_SyncRuns_Status`: `([Status]=N'Failed' OR [Status]=N'CompletedWithErrors' OR [Status]=N'Succeeded' OR [Status]=N'Running')`
- فهرس `IX_SyncRuns_CompanyId_Feed_StartedAtUtc` على (CompanyId, Feed, StartedAtUtc)
- فهرس `IX_SyncRuns_CompanyId_StartedAtUtc` على (CompanyId, StartedAtUtc)

### `erp.SyncStates`

حالة مزامنة نوع بيانات واحد لشركة واحدة (مثل «عملاء الشركة أ»): إلى أين وصلنا، ومتى نجحنا آخر مرة، وهل هي مفعّلة. نقطة المزامنة (WatermarkUtc) لا تتقدم إلا بعد نجاح الحفظ، ولا تتجاوز أقدم سجل فشل تطبيقه، فلا يضيع سجل أبداً. — عدد السطور الحالي: 2

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `CompanyId` | uniqueidentifier | لا |  | الشركة المالكة للسجل؛ أساس عزل بيانات كل شركة عن غيرها. |
| `Feed` | varchar(60) | لا |  | اسم مسار المزامنة، مثل crm.customers. |
| `SourceSystem` | varchar(20) | لا |  | نظام الشركة المصدر. |
| `WatermarkUtc` | datetime2(7) | نعم |  | أحدث وقت تعديل طُبِّق بنجاح من المصدر (UTC)؛ التشغيل التالي يطلب ما تغيّر بعده. فارغ = مزامنة كاملة. |
| `IsEnabled` | bit | لا |  | المعطّل لا يعمل آلياً ولا يدوياً حتى يُفعَّل. |
| `LastRunId` | uniqueidentifier | نعم |  | آخر تشغيل. |
| `LastRunAtUtc` | datetime2(7) | نعم |  | وقت آخر تشغيل (UTC). |
| `LastSuccessAtUtc` | datetime2(7) | نعم |  | وقت آخر تشغيل ناجح (UTC): مقياس حداثة النسخة المحلية. |
| `LastStatus` | nvarchar(20) | نعم |  | نتيجة آخر تشغيل؛ فارغة إن لم يعمل المسار بعد. القيم المسموحة: Running = جارٍ الآن.، Succeeded = اكتمل وطُبِّقت كل السجلات.، CompletedWithErrors = اكتمل، لكن بعض السجلات رُفضت وستُعاد في التشغيل التالي.، Failed = توقف (نظام الشركة غير متاح مثلاً)، ولم تتقدم نقطة المزامنة.. |
| `LastError` | nvarchar(1000) | نعم |  | آخر رسالة خطأ. |
| `ConsecutiveFailures` | int | لا |  | عدد مرات الفشل المتتالية؛ يُصفَّر عند أول نجاح. |
| `RowVersion` | timestamp | نعم |  | رقم إصدار الصف (rowversion) للتزامن المتفائل: يُرفض حفظ تعديل بُني على نسخة قديمة بدل أن يمسح تعديل مستخدم آخر. |
| `BulkLoadThroughUtc` | datetime2(7) | نعم |  | آخر وقت تعديل في المصدر شمله أول تشغيل اكتمل للمسار (F3.14): ما عُدِّل حتى هذا الوقت كان عند الشركة قبل أن تصل إليه المنصة، فهو من التحميل الأول ولو وصل لاحقاً لأنه رُفض أول مرة؛ وما بعده تغيير جديد. فارغ قبل اكتمال أول تشغيل (وعندها كل سجل من التحميل الأول)، وكذلك لمسار اكتمل أول تشغيل له قبل F3.14 أو بلا سجلات (فلا شيء بعده من التحميل الأول). |

- قيد `CK_SyncStates_Failures`: `([ConsecutiveFailures]>=(0))`
- قيد `CK_SyncStates_LastStatus`: `([LastStatus]=N'Failed' OR [LastStatus]=N'CompletedWithErrors' OR [LastStatus]=N'Succeeded' OR [LastStatus]=N'Running')`
- فهرس فريد `IX_SyncStates_CompanyId_Feed` على (CompanyId, Feed)

### `erp.__EFMigrationsHistory`

سجل تغييرات البنية (Migrations) المطبّقة على هذه الوحدة، يديره EF Core ولا يُعدَّل يدوياً. — عدد السطور الحالي: 4

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `MigrationId` | nvarchar(150) | لا | PK | معرّف الـ Migration المطبّقة (تاريخها واسمها). |
| `ProductVersion` | nvarchar(32) | لا |  | إصدار EF Core الذي طبّقها. |

### `erp.OutboxMessages`

رسالة في صندوق الصادر (Outbox Pattern). المشكلة التي يحلها: عند ترحيل فاتورة نريد أيضاً احتساب ربحيتها وإرسال إنذار إن كانت خاسرة. لو نفّذنا ذلك في نفس الطلب لتأخر رد المندوب (يخالف NFR-02)، ولو أرسلناه بعد الحفظ مباشرة ثم انقطع الخادم لضاع الحدث. الحل: نحفظ الحدث كسطر في هذا الجدول داخل نفس معاملة الفاتورة (فإما يُحفظان معاً أو لا شيء)، ثم تلتقطه خدمة خلفية وتعالجه، وتعيد المحاولة إن فشل. — عدد السطور الحالي: 0

| العمود | النوع | فارغ؟ | مفتاح | الوصف |
|---|---|---|---|---|
| `Id` | uniqueidentifier | لا | PK | المعرّف الفريد للسجل (GUID متسلسل يولَّد في الكود لتسريع الفهرسة). |
| `Type` | nvarchar(500) | لا |  | اسم نوع الحدث الكامل لإعادة بنائه عند المعالجة. |
| `Content` | nvarchar(max) | لا |  | محتوى الحدث بصيغة JSON. |
| `OccurredOnUtc` | datetime2(7) | لا |  | وقت وقوع الحدث (UTC). |
| `ProcessedOnUtc` | datetime2(7) | نعم |  | وقت معالجة الحدث بنجاح (UTC)؛ فارغ يعني لم يُعالج بعد. |
| `Attempts` | int | لا |  | عدد محاولات المعالجة. |
| `Error` | nvarchar(4000) | نعم |  | آخر رسالة خطأ عند فشل المعالجة. |

- فهرس `IX_OutboxMessages_OccurredOnUtc` على (OccurredOnUtc) حيث `([ProcessedOnUtc] IS NULL)`
