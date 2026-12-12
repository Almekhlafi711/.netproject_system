# تغطية سجل التدقيق

> **مولَّدة، لا تُعدَّل يدوياً.** من نموذج EF لكل وحدة ومن علامات التدقيق في الكود (F3.12)، ويقارنها الاختبار
> `AuditCoverageTests` بهذه النسخة: أي كيان أو تعديل مباشر يتغير حكمه يُفشل البناء حتى تُراجَع، ثم تُعاد بـ `SMARTREP_UPDATE_AUDIT=1`.

**القاعدة:** كل كيان في Domain يُدقَّق — إضافته وتعديله وحذفه، والحقول والقيمتان قبل وبعد، والمنفّذ والوقت، وجذره —
ما لم يحمل `[NotAudited]` بسبب مكتوب. والتابع يُكتب بجذره (القائمة لسطر سعرها، والدور لصلاحيته)، فيُسأل السجل عن
الجذر بأبنائه: `GET /api/v1/gov/audit-logs?rootEntityType=PriceList&rootEntityId=…`. وما تكتبه المزامنة يُنسب إلى
`system:erp-sync`، وما يكتبه النظام بلا مستخدم إلى `system`.

## الكيانات (70 مدقق، 22 غير مدقق)

| الوحدة | الكيان | التدقيق | الجذر | السبب، أو ما لا يُكتب منه |
|---|---|---|---|---|
| catalog | `DiscountRule` | ✅ | جذر |  |
| catalog | `PriceList` | ✅ | جذر |  |
| catalog | `PriceListLine` | ✅ | `PriceList` |  |
| catalog | `Product` | ✅ | جذر |  |
| catalog | `ProductCategory` | ✅ | جذر |  |
| crm | `Customer` | ✅ | جذر |  |
| crm | `CustomerAssignment` | ✅ | `Customer` |  |
| crm | `Partner` | ✅ | جذر |  |
| crm | `PartnerIncentiveTier` | ✅ | `Partner` |  |
| crm | `TargetCustomer` | ✅ | جذر |  |
| dist | `PartnerOrder` | ✅ | جذر |  |
| dist | `PartnerOrderLine` | ✅ | `PartnerOrder` |  |
| dist | `PartnerReceipt` | ✅ | جذر |  |
| dist | `PartnerReceiptAllocation` | ✅ | `PartnerReceipt` |  |
| dist | `PartnerReturn` | ✅ | جذر |  |
| dist | `PartnerReturnLine` | ✅ | `PartnerReturn` |  |
| dist | `PromoCampaign` | ✅ | جذر |  |
| dist | `Shipment` | ✅ | جذر |  |
| erp | `ApiClient` | ✅ | جذر | لا يُكتب: `LastUsedAtUtc`، `LastUsedIp`، `UsageCount` (قياس استخدام يتغير مع كل طلب ويُحدَّث مباشرة في القاعدة، لا تعديل) |
| erp | `ErpExportBatch` | ⛔ غير مدقق |  | سجل تقني لما صُدِّر إلى الـ ERP، يحفظ أسطره كما أُرسلت |
| erp | `OutboundDocument` | ⛔ غير مدقق |  | طابور الرفع إلى الـ ERP: حالة الإرسال ومحاولاته، والمستند نفسه مدقق في وحدته |
| erp | `SyncRecordError` | ⛔ غير مدقق |  | سجل تقني لما فشل تطبيقه من المزامنة |
| erp | `SyncRun` | ⛔ غير مدقق |  | سجل تشغيل المزامنة بأعداده هو أثرها نفسه، وما غيّرته مدقق باسم system:erp-sync |
| erp | `SyncState` | ⛔ غير مدقق |  | نقطة المزامنة لكل مسار: حالة تقنية تتقدم مع كل تشغيل |
| field | `Custody` | ✅ | جذر |  |
| field | `Custody.DeliveryAttachment` | ✅ | `Custody` |  |
| field | `Custody.SettlementAttachment` | ✅ | `Custody` |  |
| field | `DailyClosing` | ✅ | جذر |  |
| field | `Expense` | ✅ | جذر |  |
| field | `Expense.Attachment` | ✅ | `Expense` |  |
| field | `FieldAlert` | ✅ | جذر |  |
| field | `GpsPoint` | ⛔ غير مدقق |  | قراءات تتبع كثيفة للإضافة فقط لا تُعدَّل، تُؤرشف بسياسة الاحتفاظ (NFR-11) |
| field | `Trip` | ✅ | جذر |  |
| field | `Visit` | ✅ | جذر |  |
| gov | `ApprovalParty` | ✅ | `ApprovalRequest` |  |
| gov | `ApprovalRequest` | ✅ | جذر |  |
| gov | `ApprovalStep` | ✅ | `ApprovalRequest` |  |
| gov | `ArchiveAttachment` | ✅ | `ArchiveRecord` |  |
| gov | `ArchiveEditRequest` | ✅ | جذر |  |
| gov | `ArchiveRecord` | ✅ | جذر |  |
| gov | `ArchiveVersion` | ⛔ غير مدقق |  | نسخ السجل المؤرشف هي تاريخه نفسه: جدول Ledger للإضافة فقط لا يُعدَّل ولا يُحذف |
| gov | `DocumentSequence` | ⛔ غير مدقق |  | عدّاد الترقيم: كل رقم مسجل على مستنده المدقق |
| gov | `IdempotentRequest` | ⛔ غير مدقق |  | ذاكرة تقنية لحجز الطلبات وردودها، تُحذف بعد انتهائها |
| gov | `SystemPolicy` | ✅ | جذر |  |
| identity | `AppRole` | ✅ | جذر |  |
| identity | `AppRoleClaim` | ✅ | `AppRole` |  |
| identity | `AppUser` | ✅ | جذر |  |
| identity | `AppUserRole` | ✅ | `AppUser` |  |
| identity | `PermissionGrant` | ✅ | جذر |  |
| identity | `RefreshToken` | ⛔ غير مدقق |  | سر الجلسة (تجزئة رمز التجديد)، وفتح الجلسات وإغلاقها مسجل في أحداث الدخول (F1.5) |
| identity | `SignInEvent` | ✅ | جذر |  |
| identity | `TeamMembershipChange` | ⛔ غير مدقق |  | تاريخ عضوية الفرق سجل بذاته للإضافة فقط: من نُقل إلى أي فريق ومتى ومن نقله |
| identity | `UserDevice` | ✅ | `AppUser` |  |
| inv | `CountLine` | ✅ | `StockCount` |  |
| inv | `RequestLine` | ✅ | `StockRequest` |  |
| inv | `StockBalance` | ⛔ غير مدقق |  | رصيد مشتق من دفتر الحركات يتغير مع كل حركة |
| inv | `StockCount` | ✅ | جذر |  |
| inv | `StockLocation` | ✅ | جذر |  |
| inv | `StockMovement` | ⛔ غير مدقق |  | دفتر حركة المخزون للإضافة فقط: كل حركة تحمل مستندها ومنفّذها ووقتها |
| inv | `StockRequest` | ✅ | جذر |  |
| inv | `StockTransfer` | ✅ | جذر |  |
| inv | `TransferLine` | ✅ | `StockTransfer` |  |
| inv | `TransferVariance` | ✅ | جذر |  |
| inv | `TransferVarianceLine` | ✅ | `TransferVariance` |  |
| notify | `Conversation` | ⛔ غير مدقق |  | مراسلات بين المستخدمين، لا سجل تجاري |
| notify | `ConversationParticipant` | ⛔ غير مدقق |  | المشاركون في مراسلة ووقت قراءة كلٍّ منهم، لا سجل تجاري |
| notify | `Message` | ⛔ غير مدقق |  | رسائل بين المستخدمين، لا سجل تجاري |
| notify | `PerformanceNote` | ✅ | جذر |  |
| notify | `UserNotification` | ⛔ غير مدقق |  | تسليم الإشعارات وقراءتها، لا سجل تجاري |
| org | `Branch` | ✅ | جذر |  |
| org | `Company` | ✅ | جذر |  |
| org | `Team` | ✅ | جذر |  |
| org | `Territory` | ✅ | جذر |  |
| planning | `RoutePlan` | ✅ | جذر |  |
| planning | `RoutePlanStop` | ✅ | `RoutePlan` |  |
| planning | `SalesTarget` | ✅ | جذر |  |
| planning | `TargetLine` | ✅ | `SalesTarget` |  |
| profit | `CostParameter` | ✅ | جذر |  |
| profit | `CreditAccrual` | ⛔ غير مدقق |  | تكلفة ائتمان يحسبها المحرك من الذمم |
| profit | `ProfitAlert` | ✅ | جذر |  |
| profit | `ProfitEntry` | ⛔ غير مدقق |  | قيد ربحية يحسبه المحرك من مستند مدقق ويعيد حسابه |
| profit | `ProfitForecast` | ⛔ غير مدقق |  | توقع يحسبه النظام ويعيد حسابه |
| profit | `ProfitPosting` | ⛔ غير مدقق |  | علامة ترحيل مستند إلى دفتر الربحية، يكتبها المحرك |
| profit | `Recommendation` | ✅ | جذر |  |
| sales | `CreditNote` | ✅ | جذر |  |
| sales | `CustomerErpBalance` | ⛔ غير مدقق |  | نسخة من رصيد الـ ERP تُحدَّث مع كل استعلام ومزامنة؛ القرار الائتماني نفسه محفوظ على الفاتورة |
| sales | `Invoice` | ✅ | جذر |  |
| sales | `InvoiceLine` | ✅ | `Invoice` |  |
| sales | `Receipt` | ✅ | جذر |  |
| sales | `ReceiptAllocation` | ✅ | `Receipt` |  |
| sales | `ReturnLine` | ✅ | `SalesReturn` |  |
| sales | `SalesReturn` | ✅ | جذر |  |

## التعديل المباشر في القاعدة وSQL المباشر

لا يمر بالمعترض، فلا يُسمح به على المدقق إلا وهو يكتب سطره صراحة في معاملته.

| الملف | المواضع | الحكم | الكيان | السبب |
|---|---|---|---|---|
| `src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/DocumentNumbering.cs` | 1 | كيان غير مدقق | `DocumentSequence` | الرقم الرسمي التالي للمستند (MERGE بقفل في معاملة المستند) |
| `src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/Documentation/SchemaDocumentation.cs` | 2 | لا صفوف بيانات | — | أوصاف الجداول والأعمدة في القاعدة (extended properties) عند الإقلاع |
| `src/BuildingBlocks/SmartRep.Infrastructure.Common/Persistence/Interceptors/SessionContextInterceptor.cs` | 1 | لا صفوف بيانات | — | سياق الجلسة لعزل الصفوف (sp_set_session_context) عند فتح الاتصال |
| `src/Modules/Customers/SmartRep.Customers.Infrastructure/Persistence/SqlCodeGenerator.cs` | 1 | كيان غير مدقق | `DocumentSequence` | رمز العميل المحلي التالي |
| `src/Modules/Field/SmartRep.Field.Infrastructure/Persistence/SqlFieldNumbers.cs` | 1 | كيان غير مدقق | `DocumentSequence` | رقم مستند الميدان التالي |
| `src/Modules/Governance/SmartRep.Governance.Infrastructure/Services/IdempotencyStore.cs` | 3 | كيان غير مدقق | `IdempotentRequest` | حجز مفتاح الطلب وإيجاره وادعاؤه في معاملة العملية وحفظ رده وتحريره (F7.1)، وحذف المنتهي: سجل تقني غير مدقق |
| `src/Modules/Identity/SmartRep.Identity.Application/Auth/PurgeSignInEvents.cs` | 1 | يكتب سطره صراحة | `SignInEvent` | حذف ما تجاوز مدة الاحتفاظ: كل دفعة تكتب سطرها (العدد والحد) في معاملتها |
| `src/Modules/Integration/SmartRep.Integration.Infrastructure/Security/ApiKeyAuthenticationHandler.cs` | 1 | خصائص غير مدققة: `LastUsedAtUtc`، `LastUsedIp`، `UsageCount` | `ApiClient` | آخر استخدام للمفتاح وعدّاده مع كل طلب |
| `src/Modules/Inventory/SmartRep.Inventory.Infrastructure/Persistence/SqlDocumentNumbers.cs` | 1 | كيان غير مدقق | `DocumentSequence` | رقم مستند المخزون التالي |
| `src/Modules/Inventory/SmartRep.Inventory.Infrastructure/Persistence/ToleranceLock.cs` | 1 | لا صفوف بيانات | — | قفل السقف اليومي للتسوية الآلية (sp_getapplock) في معاملة الاستلام، لا يكتب صفاً |
| `src/Modules/Notifications/SmartRep.Notifications.Application/Messaging/MessagingCommands.cs` | 1 | كيان غير مدقق | `ConversationParticipant` | وقت آخر قراءة للمشارك في المراسلة |
| `src/Modules/Sales/SmartRep.Sales.Infrastructure/Persistence/SalesUnitOfWork.cs` | 1 | لا صفوف بيانات | — | قفلا ائتمان العميل وسيارة المندوب (sp_getapplock) في معاملة البيع والاعتماد (F7.4)، لا يكتب صفاً |
| `src/Modules/Sales/SmartRep.Sales.Infrastructure/SalesSeeder.cs` | 2 | كيان غير مدقق | `DocumentSequence` | بيانات العرض: تحريك عدّاد الترقيم بعد آخر رقم مزروع، وقراءته |
