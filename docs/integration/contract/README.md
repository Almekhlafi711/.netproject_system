# عقد التكامل v1 (المنشور)

هذا المجلد هو **ما يُعطى لأي جهة تربط نظام الـ ERP الخاص بها بالمنصة**. أُنشئ في F0.7 (2026-12-03).

| الملف | المجال | الموارد اليوم |
|---|---|---|
| [`v1/accounting.json`](v1/accounting.json) | المحاسبة والإعدادات (نواة الـ ERP) | `ping`، `company`، `branches` |
| [`v1/inventory.json`](v1/inventory.json) | المخزون | `ping`، `product-categories`، `products` (سبرنت 3) |
| [`v1/crm.json`](v1/crm.json) | العملاء | `ping`، `customers`، `partners`، والإرسال `POST customer-requests` (سبرنت 3) |
| [`v1/sales.json`](v1/sales.json) | المبيعات | `ping`، `price-lists` بأسعارها (سبرنت 3) |
| [`v1/hr.json`](v1/hr.json) | الموارد البشرية (اختياري) | `ping` |

كل ملف وصف OpenAPI 3.1 لمسارات مجاله تحت `/{المجال}/v1/`، وفي مقدمته مبادئ العقد: المصادقة (`X-Api-Key` أو
`Authorization: Bearer`)، والجلب بـ `changedSince` والمؤشر، والتعطيل لا الحذف، وأوقات UTC، والإرسال بمفتاح منع تكرار،
والأخطاء بصيغة ProblemDetails. يُقرأ بأي عارض OpenAPI، أو من المحاكي وهو يعمل: `http://localhost:5201/scalar`.

تُضاف الموارد مع كل وحدة في مرورنا عليها (docs/plan)، فالمجالات التي فيها `ping` وحده لم تصلها وحداتها بعد.

## من أين يأتي

**لا يُعدَّل يدوياً.** يُولَّد من محاكي أنظمة الشركة (`backend/src/Tools/SmartRep.CompanySimulator`، `/openapi/{المجال}.json`)،
وهو المحاكي نفسه الذي تجتاز عليه المنصة اختبارات التوافق، فالمنشور هو السلوك المختبر. ثلاثة اختبارات تحرسه في كل تشغيل للخط:

- `PublishedContract_MatchesTheSimulator`: الملف يطابق ما يولّده المحاكي، ورسالة الفشل تسرد الموارد والنماذج المضافة
  والمحذوفة والمعدّلة.
- `EveryFieldThePlatformReads_IsPublished`: كل حقل تقرؤه المنصة في كل مورد قراءة (`SyncFeedCatalog.Contract`) موصوف في
  الملف بنوعه، وما لا تقبله فارغاً مُلزَم فيه ولا يقبل `null`. والقوائم (أسعار القائمة) تُقارن بعناصرها.
- `EveryFieldThePlatformSends_IsPublished`: كل حقل ترسله المنصة في كل مورد إرسال (`OutboundResources`) موصوف بنوعه، وما
  يلزمه الملف بقيمة لا تتركه المنصة فارغاً.

إعادة التوليد بعد تغيير مقصود في المحاكي، من مجلد `backend` (لا تحتاج قاعدة بيانات):

```bash
SMARTREP_UPDATE_OPENAPI=1 dotnet test --project tests/SmartRep.IntegrationTests --filter-class 'SmartRep.IntegrationTests.Contracts.PublishedContractTests'
```

الإضافة (مورد أو حقل جديد) مقبولة على v1. أما حذف حقل أو مورد أو تغيير نوعه فيكسر الأنظمة المرتبطة: يُضاف `v2/` بجانبه.
