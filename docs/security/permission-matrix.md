# مصفوفة الصلاحيات

> **وثيقة معتمدة مولَّدة من الكود.** تُقارن آلياً بالكود في كل تشغيل للاختبارات (`PermissionCoverageTests`):
> أي تغيير في صلاحيات دور أو في حماية نقطة API يُفشل الاختبار حتى تُراجَع هذه الوثيقة وتُعتمد ثم يُعاد توليدها
> بتشغيل الاختبارات مع `SMARTREP_UPDATE_MATRIX=1`. لا تُعدَّل يدوياً.

الصلاحيات في القسم 1 هي **الأساسية** لكل وظيفة، ثابتة بالكود: الزرع يطابقها في القاعدة مع كل تشغيل، ولا تُعدَّل من
الواجهة (ADR-0006). ما يحتاجه موظف بعينه فوق وظيفته يُمنح له **صلاحية إضافية** بسبب ومدة اختيارية (القسم 3).

## 1. الأدوار وصلاحياتها الأساسية

| الصلاحية | المعنى | مندوب المبيعات | المشرف الميداني | مدير المبيعات | المدير المالي | أمين المستودع | المدير العام | مسؤول النظام | مسؤول تقنية المعلومات |
|---|---|---|---|---|---|---|---|---|---|
| **org** | | | | | | | | | |
| `org.structure.read` | عرض الهيكل التنظيمي |  | ✓ | ✓ | ✓ |  | ✓ | ✓ |  |
| `org.structure.manage` | إدارة المناطق البيعية والفرق |  |  | ✓ |  |  |  |  |  |
| `org.teams.assign` | توزيع المناديب على الفرق وتكليف المشرفين |  |  | ✓ |  |  | ✓ |  |  |
| **identity** | | | | | | | | | |
| `identity.users.read` | عرض المستخدمين |  |  |  |  |  | ✓ | ✓ |  |
| `identity.users.manage` | إدارة المستخدمين ونطاق بياناتهم |  |  |  |  |  |  | ✓ |  |
| `identity.permissions.grant` | منح الصلاحيات الإضافية للموظفين وسحبها |  |  |  |  |  | ✓ | ✓ |  |
| **catalog** | | | | | | | | | |
| `catalog.products.read` | عرض المنتجات والأسعار | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |
| `catalog.prices.manage` | ضبط الحدود الدنيا للأسعار وقواعد الخصم |  |  | ✓ |  |  |  |  |  |
| `catalog.cost.read` | رؤية التكلفة والهامش وقيمة المخزون بالتكلفة |  | ✓ | ✓ | ✓ |  | ✓ |  |  |
| **customers** | | | | | | | | | |
| `customers.customers.read` | عرض العملاء | ✓ | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `customers.customers.manage` | الحقول المحلية للعملاء وإيقاف الآجل الميداني |  |  | ✓ |  |  |  |  |  |
| `customers.assignments.manage` | إسناد العملاء وتحويلهم |  | ✓ | ✓ |  |  |  |  |  |
| `customers.prospects.submit` | رفع عميل مستهدف | ✓ |  |  |  |  |  |  |  |
| `customers.prospects.review` | مراجعة العملاء المستهدفين |  | ✓ | ✓ |  |  |  |  |  |
| `customers.partners.manage` | إدارة الموزعين والوكلاء |  |  | ✓ |  |  |  |  |  |
| **planning** | | | | | | | | | |
| `planning.plans.read` | عرض خطط السير والأهداف | ✓ | ✓ | ✓ |  |  | ✓ |  |  |
| `planning.plans.manage` | إعداد خطط السير |  | ✓ | ✓ |  |  |  |  |  |
| `planning.plans.approve` | اعتماد خطط السير والأهداف |  |  | ✓ |  |  | ✓ |  |  |
| `planning.targets.manage` | إعداد الأهداف |  | ✓ | ✓ |  |  |  |  |  |
| **field** | | | | | | | | | |
| `field.trips.execute` | تنفيذ الرحلة والزيارات | ✓ |  |  |  |  |  |  |  |
| `field.tracking.read` | متابعة الفريق على الخريطة |  | ✓ | ✓ |  |  | ✓ |  |  |
| `field.expenses.create` | تسجيل المصروفات الميدانية | ✓ |  |  |  |  |  |  |  |
| `field.closing.approve` | اعتماد فروق الإغلاق اليومي |  | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `field.custody.request` | طلب عهدة (سلفة نقدية أو أصل) | ✓ | ✓ |  |  |  |  |  |  |
| `field.custody.manage` | تسليم العهد وتسويتها بمحاضر موثقة |  |  | ✓ | ✓ | ✓ |  |  |  |
| **inventory** | | | | | | | | | |
| `inventory.stock.read` | عرض أرصدة المخزون | ✓ | ✓ | ✓ |  | ✓ | ✓ |  |  |
| `inventory.requests.create` | طلب مخزون | ✓ |  |  |  |  |  |  |  |
| `inventory.loading.execute` | تنفيذ أوامر التحميل |  |  |  |  | ✓ |  |  |  |
| `inventory.transfers.execute` | تحويل المخزون |  |  |  |  | ✓ |  |  |  |
| `inventory.receipts.confirm` | تأكيد استلام المخزون | ✓ |  |  |  | ✓ |  |  |  |
| `inventory.counts.perform` | جرد مخزون السيارة | ✓ |  |  |  |  |  |  |  |
| `inventory.adjustments.approve` | اعتماد تسويات الجرد |  | ✓ |  |  |  |  |  |  |
| `inventory.variance.approve` | اعتماد تسوية فروق الاستلام |  |  | ✓ |  |  | ✓ |  |  |
| **sales** | | | | | | | | | |
| `sales.invoices.create` | إصدار فواتير البيع | ✓ |  |  |  |  |  |  |  |
| `sales.documents.read` | عرض المستندات | ✓ | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `sales.collections.create` | تسجيل التحصيل | ✓ |  |  |  |  |  |  |  |
| `sales.returns.create` | تسجيل المرتجعات | ✓ |  |  |  |  |  |  |  |
| `sales.receivables.read` | عرض الذمم وأعمار الديون | ✓ | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `sales.creditnotes.issue` | إصدار إشعار دائن على فاتورة مرحّلة |  |  | ✓ |  |  |  |  |  |
| **distribution** | | | | | | | | | |
| `distribution.operations.read` | عرض عمليات الموزعين والوكلاء وكشوف حساباتهم |  |  | ✓ | ✓ |  | ✓ |  |  |
| `distribution.operations.manage` | تسجيل طلبيات الموزعين والوكلاء وتحصيلاتهم ومرتجعاتهم وشحناتهم وحملاتهم |  |  | ✓ |  |  |  |  |  |
| **governance** | | | | | | | | | |
| `governance.approvals.decide` | البت في طلبات الاعتماد |  | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `governance.audit.read` | مراجعة سجل التدقيق |  |  |  |  |  |  | ✓ |  |
| `governance.policies.technical` | ضبط السياسات التقنية (الأمن، التتبع، التنبؤ) |  |  |  |  |  |  | ✓ | ✓ |
| `governance.policies.business` | ضبط السياسات التجارية (الاعتماد، الميدان، التخطيط، المبيعات) |  |  |  |  |  | ✓ |  |  |
| **profitability** | | | | | | | | | |
| `profitability.reports.read` | عرض تقارير الربحية |  | ✓ | ✓ | ✓ |  | ✓ |  |  |
| `profitability.costparams.manage` | ضبط معاملات التكلفة |  |  |  | ✓ |  |  |  |  |
| `profitability.alerts.receive` | استقبال إنذارات الخسارة |  |  | ✓ | ✓ |  | ✓ |  |  |
| `profitability.recommendations.decide` | البت في التوصيات |  |  | ✓ |  |  | ✓ |  |  |
| **notify** | | | | | | | | | |
| `notify.messages.use` | المراسلات الداخلية | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `notify.broadcasts.send` | إرسال الإعلانات لفريق/فرع/الشركة |  | ✓ | ✓ |  |  | ✓ |  |  |
| `notify.notes.write` | كتابة ملاحظات الأداء للمناديب ومتابعتها |  | ✓ | ✓ |  |  |  |  |  |
| `notify.notes.read` | الاطلاع على ملاحظات الأداء في النطاق |  | ✓ | ✓ |  |  | ✓ |  |  |
| **archive** | | | | | | | | | |
| `archive.records.read` | عرض الأرشيف |  | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |
| `archive.records.manage` | أرشفة المستندات وإرفاقها وقفلها وطلب تعديلها |  | ✓ | ✓ | ✓ | ✓ |  |  |  |
| `archive.requests.review` | مراجعة طلبات تعديل الأرشيف |  |  | ✓ |  |  | ✓ |  |  |
| `archive.records.override` | تجاوز قفل الأرشيف (المدير العام) |  |  |  |  |  | ✓ |  |  |
| **integration** | | | | | | | | | |
| `integration.connectors.manage` | إدارة موصّلات التكامل |  |  |  |  |  |  |  | ✓ |
| `integration.clients.manage` | إدارة عملاء الـ API الخارجيين |  |  |  |  |  |  |  | ✓ |
| `integration.sync.read` | متابعة المزامنة مع أنظمة الشركة وطابور الإرسال |  |  |  |  |  |  |  | ✓ |
| **المجموع** | | 17 | 24 | 36 | 16 | 9 | 27 | 7 | 5 |

## 2. فصل المهام

صلاحيات لا تجتمع لمستخدم واحد (FR-35)، أساسيةً كانت أو إضافية، تُرفض عند تغيير أدوار المستخدم أو منحه صلاحية إضافية:

| الصلاحية الأولى | لا تجتمع مع |
|---|---|
| `inventory.counts.perform` (جرد مخزون السيارة) | `inventory.adjustments.approve` (اعتماد تسويات الجرد) |
| `field.trips.execute` (تنفيذ الرحلة والزيارات) | `field.closing.approve` (اعتماد فروق الإغلاق اليومي) |
| `field.custody.request` (طلب عهدة (سلفة نقدية أو أصل)) | `field.custody.manage` (تسليم العهد وتسويتها بمحاضر موثقة) |
| `inventory.receipts.confirm` (تأكيد استلام المخزون) | `inventory.variance.approve` (اعتماد تسوية فروق الاستلام) |
| `inventory.transfers.execute` (تحويل المخزون) | `inventory.variance.approve` (اعتماد تسوية فروق الاستلام) |
| `inventory.loading.execute` (تنفيذ أوامر التحميل) | `inventory.variance.approve` (اعتماد تسوية فروق الاستلام) |
| `sales.invoices.create` (إصدار فواتير البيع) | `governance.approvals.decide` (البت في طلبات الاعتماد) |
| `sales.invoices.create` (إصدار فواتير البيع) | `sales.creditnotes.issue` (إصدار إشعار دائن على فاتورة مرحّلة) |

وقواعد مكمّلة في منطق العمل: لا يعتمد المستخدم طلباً أنشأه بنفسه (BR-02)، ولا يملك مسؤول النظام ولا مسؤول
تقنية المعلومات أي صلاحية تجارية (BR-03، ظاهر في القسم 1).

## 3. الصلاحيات الإضافية (ADR-0006)

يمنحها لموظف بعينه: المدير العام، مسؤول النظام (صلاحية `identity.permissions.grant`)، بسبب إلزامي ومدة اختيارية،
ويسحبها أيٌّ منهم بسبب. المنح والسحب يسريان فوراً، والمنتهية مدتها تسقط في لحظتها. القيود:

1. لا يمنح أحدٌ نفسه.
2. صلاحيات التحكم في الوصول لا تُمنح إضافياً: `identity.permissions.grant` (منح الصلاحيات الإضافية للموظفين وسحبها)، `identity.users.manage` (إدارة المستخدمين ونطاق بياناتهم)، `integration.clients.manage` (إدارة عملاء الـ API الخارجيين).
3. لا صلاحية تجارية لمسؤول النظام ولا لمسؤول تقنية المعلومات (BR-03).
4. لا تجتمع صلاحيتان متعارضتان (القسم 2) بين الأساسية والإضافية السارية والجديدة.

ولا تُمنح صلاحية هي ضمن وظيفة الموظف أصلاً، ولا تُغيَّر وظيفته إلى ما يخالف صلاحياته الإضافية السارية.

## 4. نقاط الـ API المحمية بصلاحية

208 نقطة من 227. «أو» = تكفي إحدى الصلاحيات؛ وتعدد السطور في الخانة = يلزم الجميع.

### `archive`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/archive/edit-requests` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/archive/edit-requests/{id:guid}/review` | `archive.records.read`<br/>`archive.requests.review` | مدير المبيعات، المدير العام |
| GET | `/api/v1/archive/insights` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| GET | `/api/v1/archive/records` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/archive/records` | `archive.records.read`<br/>`archive.records.manage` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع |
| GET | `/api/v1/archive/records/{id:guid}` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/archive/records/{id:guid}/attachments` | `archive.records.read`<br/>`archive.records.manage` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع |
| GET | `/api/v1/archive/records/{id:guid}/attachments/{attachmentId:guid}` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/archive/records/{id:guid}/edit-requests` | `archive.records.read`<br/>`archive.records.manage` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع |
| POST | `/api/v1/archive/records/{id:guid}/lock` | `archive.records.read`<br/>`archive.records.manage` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع |
| POST | `/api/v1/archive/records/{id:guid}/override` | `archive.records.read`<br/>`archive.records.override` | المدير العام |
| GET | `/api/v1/archive/stats` | `archive.records.read` | المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |

### `catalog`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/catalog/discounts` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/catalog/discounts` | `catalog.prices.manage` | مدير المبيعات |
| PUT | `/api/v1/catalog/discounts/{id:guid}/active` | `catalog.prices.manage` | مدير المبيعات |
| GET | `/api/v1/catalog/price-lists` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| GET | `/api/v1/catalog/price-lists/{id:guid}` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| PUT | `/api/v1/catalog/price-lists/{id:guid}/min-prices` | `catalog.prices.manage` | مدير المبيعات |
| GET | `/api/v1/catalog/products` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| GET | `/api/v1/catalog/products/categories` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| GET | `/api/v1/catalog/products/stats` | `catalog.products.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |

### `crm`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| POST | `/api/v1/crm/assignments` | `customers.assignments.manage` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/crm/assignments/log` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/crm/assignments/reps` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/crm/customers` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/crm/customers/stats` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/crm/customers/{id:guid}` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| PUT | `/api/v1/crm/customers/{id:guid}/credit-hold` | `customers.customers.manage` | مدير المبيعات |
| PUT | `/api/v1/crm/customers/{id:guid}/field-profile` | `customers.customers.manage` | مدير المبيعات |
| GET | `/api/v1/crm/partners` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/crm/partners` | `customers.partners.manage` | مدير المبيعات |
| PUT | `/api/v1/crm/partners/{id:guid}` | `customers.partners.manage` | مدير المبيعات |
| PUT | `/api/v1/crm/partners/{id:guid}/active` | `customers.partners.manage` | مدير المبيعات |
| GET | `/api/v1/crm/prospects` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/crm/prospects` | `customers.prospects.submit` | مندوب المبيعات |
| GET | `/api/v1/crm/prospects/counts` | `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/crm/prospects/{id:guid}/approve` | `customers.prospects.review` | المشرف الميداني، مدير المبيعات |
| POST | `/api/v1/crm/prospects/{id:guid}/reject` | `customers.prospects.review` | المشرف الميداني، مدير المبيعات |

### `distribution`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| POST | `/api/v1/distribution/campaigns` | `distribution.operations.manage` | مدير المبيعات |
| GET | `/api/v1/distribution/catalog/{partnerId:guid}` | `distribution.operations.manage` | مدير المبيعات |
| GET | `/api/v1/distribution/documents` | `distribution.operations.read` | مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/distribution/orders` | `distribution.operations.read` | مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/distribution/orders` | `distribution.operations.manage` | مدير المبيعات |
| POST | `/api/v1/distribution/orders/preview` | `distribution.operations.manage` | مدير المبيعات |
| GET | `/api/v1/distribution/orders/{id:guid}` | `distribution.operations.read` | مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/distribution/orders/{id:guid}/cancel` | `distribution.operations.manage` | مدير المبيعات |
| GET | `/api/v1/distribution/overview` | `distribution.operations.read` | مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/distribution/partners/{partnerId:guid}/account` | `distribution.operations.read` | مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/distribution/receipts` | `distribution.operations.manage` | مدير المبيعات |
| POST | `/api/v1/distribution/returns` | `distribution.operations.manage` | مدير المبيعات |
| POST | `/api/v1/distribution/shipments` | `distribution.operations.manage` | مدير المبيعات |

### `erp`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| POST | `/api/v1/erp/batches/{id:guid}/resend` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| GET | `/api/v1/erp/board` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| POST | `/api/v1/erp/export` | `integration.connectors.manage` | مسؤول تقنية المعلومات |

### `field`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/field/alerts` | `field.tracking.read` | المشرف الميداني، مدير المبيعات، المدير العام |
| POST | `/api/v1/field/alerts/{id:guid}/acknowledge` | `field.tracking.read` | المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/field/closings` | `field.tracking.read` أو `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/field/custodies` | `field.custody.request` أو `field.custody.manage` أو `governance.approvals.decide` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام |
| POST | `/api/v1/field/custodies` | `field.custody.request` | مندوب المبيعات، المشرف الميداني |
| POST | `/api/v1/field/custodies/{id:guid}/deliver` | `field.custody.manage` | مدير المبيعات، المدير المالي، أمين المستودع |
| POST | `/api/v1/field/custodies/{id:guid}/settle` | `field.custody.manage` | مدير المبيعات، المدير المالي، أمين المستودع |
| GET | `/api/v1/field/expenses` | `field.expenses.create` أو `field.tracking.read` أو `governance.approvals.decide` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/field/live` | `field.tracking.read` | المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/field/me/closing` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/closing` | `field.trips.execute` | مندوب المبيعات |
| GET | `/api/v1/field/me/day` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/expenses` | `field.expenses.create` | مندوب المبيعات |
| POST | `/api/v1/field/me/trip/close` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/trip/points` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/trip/start` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/visits` | `field.trips.execute` | مندوب المبيعات |
| POST | `/api/v1/field/me/visits/{id:guid}/checkout` | `field.trips.execute` | مندوب المبيعات |
| GET | `/api/v1/field/trips` | `field.tracking.read` أو `field.trips.execute` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/field/trips/{id:guid}` | `field.tracking.read` أو `field.trips.execute` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/field/visits` | `field.tracking.read` أو `field.trips.execute` أو `customers.customers.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/field/visits/stats` | `field.tracking.read` أو `field.trips.execute` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |

### `gov`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| POST | `/api/v1/gov/approvals/{id:guid}/decide` | `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/gov/audit-logs` | `governance.audit.read` | مسؤول النظام |
| GET | `/api/v1/gov/policies` | `governance.policies.technical` أو `governance.policies.business` | المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| PUT | `/api/v1/gov/policies/{key}` | `governance.policies.technical` أو `governance.policies.business` | المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |

### `identity`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/identity/access-options` | `identity.users.read` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/permission-grants` | `identity.users.read` | المدير العام، مسؤول النظام |
| POST | `/api/v1/identity/permission-grants/{id:guid}/revoke` | `identity.permissions.grant` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/permissions` | `identity.users.read` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/roles` | `identity.users.read` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/sign-in-events` | `identity.users.read` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/users` | `identity.users.read` | المدير العام، مسؤول النظام |
| POST | `/api/v1/identity/users` | `identity.users.manage` | مسؤول النظام |
| PUT | `/api/v1/identity/users/{id:guid}/access` | `identity.users.manage` | مسؤول النظام |
| PUT | `/api/v1/identity/users/{id:guid}/active` | `identity.users.manage` | مسؤول النظام |
| GET | `/api/v1/identity/users/{id:guid}/devices` | `identity.users.read` | المدير العام، مسؤول النظام |
| PUT | `/api/v1/identity/users/{id:guid}/devices/{deviceId:guid}` | `identity.users.manage` | مسؤول النظام |
| POST | `/api/v1/identity/users/{id:guid}/permission-grants` | `identity.permissions.grant` | المدير العام، مسؤول النظام |
| GET | `/api/v1/identity/users/{id:guid}/permissions` | `identity.users.read` | المدير العام، مسؤول النظام |
| POST | `/api/v1/identity/users/{id:guid}/reset-password` | `identity.users.manage` | مسؤول النظام |

### `integration`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/integration/clients` | `integration.clients.manage` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/clients` | `integration.clients.manage` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/clients/{id:guid}/revoke` | `integration.clients.manage` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/clients/{id:guid}/rotate` | `integration.clients.manage` | مسؤول تقنية المعلومات |
| GET | `/api/v1/integration/outbound` | `integration.sync.read` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/outbound/{id:guid}/retry` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| GET | `/api/v1/integration/sync` | `integration.sync.read` | مسؤول تقنية المعلومات |
| GET | `/api/v1/integration/sync/errors` | `integration.sync.read` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/sync/run` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| GET | `/api/v1/integration/sync/runs` | `integration.sync.read` | مسؤول تقنية المعلومات |
| PUT | `/api/v1/integration/sync/{feed}/enabled` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| POST | `/api/v1/integration/sync/{feed}/reset` | `integration.connectors.manage` | مسؤول تقنية المعلومات |
| GET | `/api/v1/integration/systems` | `integration.sync.read` | مسؤول تقنية المعلومات |

### `inventory`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/inventory/balances` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| GET | `/api/v1/inventory/counts` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| POST | `/api/v1/inventory/counts` | `inventory.counts.perform` | مندوب المبيعات |
| POST | `/api/v1/inventory/counts/{id:guid}/review` | `inventory.adjustments.approve` | المشرف الميداني |
| GET | `/api/v1/inventory/locations` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| POST | `/api/v1/inventory/locations` | `inventory.transfers.execute` | أمين المستودع |
| GET | `/api/v1/inventory/movements` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| GET | `/api/v1/inventory/my-van` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| GET | `/api/v1/inventory/overview` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| GET | `/api/v1/inventory/requests` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| POST | `/api/v1/inventory/requests` | `inventory.requests.create` | مندوب المبيعات |
| POST | `/api/v1/inventory/requests/{id:guid}/cancel` | `inventory.requests.create` | مندوب المبيعات |
| POST | `/api/v1/inventory/requests/{id:guid}/load` | `inventory.loading.execute` | أمين المستودع |
| POST | `/api/v1/inventory/requests/{id:guid}/reject` | `inventory.loading.execute` | أمين المستودع |
| GET | `/api/v1/inventory/transfers` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| POST | `/api/v1/inventory/transfers` | `inventory.transfers.execute` | أمين المستودع |
| POST | `/api/v1/inventory/transfers/{id:guid}/receive` | `inventory.receipts.confirm` | مندوب المبيعات، أمين المستودع |
| GET | `/api/v1/inventory/variances` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| GET | `/api/v1/inventory/variances/{id:guid}` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |
| POST | `/api/v1/inventory/variances/{id:guid}/retry-settlement` | `inventory.variance.approve` | مدير المبيعات، المدير العام |
| POST | `/api/v1/inventory/variances/{id:guid}/statement` | `inventory.stock.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، أمين المستودع، المدير العام |

### `notify`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/notify/broadcasts` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| POST | `/api/v1/notify/broadcasts` | `notify.messages.use`<br/>`notify.broadcasts.send` | المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/notify/contacts` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| GET | `/api/v1/notify/conversations/{id:guid}/messages` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| POST | `/api/v1/notify/conversations/{id:guid}/read` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| POST | `/api/v1/notify/messages` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |
| GET | `/api/v1/notify/notes` | `notify.notes.read` | المشرف الميداني، مدير المبيعات، المدير العام |
| POST | `/api/v1/notify/notes` | `notify.notes.write` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/notify/notes/summary` | `notify.notes.read` | المشرف الميداني، مدير المبيعات، المدير العام |
| POST | `/api/v1/notify/notes/{id:guid}/resolve` | `notify.notes.write` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/notify/unread-count` | `notify.messages.use` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، أمين المستودع، المدير العام، مسؤول النظام، مسؤول تقنية المعلومات |

### `org`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/org/branches` | `org.structure.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام، مسؤول النظام |
| GET | `/api/v1/org/branches/{id:guid}` | `org.structure.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام، مسؤول النظام |
| GET | `/api/v1/org/company` | `org.structure.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام، مسؤول النظام |
| GET | `/api/v1/org/teams` | `org.structure.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام، مسؤول النظام |
| POST | `/api/v1/org/teams` | `org.structure.manage` | مدير المبيعات |
| PUT | `/api/v1/org/teams/{id:guid}` | `org.structure.manage` | مدير المبيعات |
| POST | `/api/v1/org/teams/{id:guid}/deactivate` | `org.structure.manage` | مدير المبيعات |
| GET | `/api/v1/org/territories` | `org.structure.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام، مسؤول النظام |
| POST | `/api/v1/org/territories` | `org.structure.manage` | مدير المبيعات |
| PUT | `/api/v1/org/territories/{id:guid}` | `org.structure.manage` | مدير المبيعات |
| POST | `/api/v1/org/territories/{id:guid}/deactivate` | `org.structure.manage` | مدير المبيعات |

### `planning`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/planning/day` | `planning.plans.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/planning/overview` | `planning.plans.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| GET | `/api/v1/planning/plans` | `planning.plans.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| POST | `/api/v1/planning/plans` | `planning.plans.manage` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/planning/plans/{id:guid}` | `planning.plans.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| POST | `/api/v1/planning/plans/{id:guid}/copy` | `planning.plans.manage` | المشرف الميداني، مدير المبيعات |
| POST | `/api/v1/planning/plans/{id:guid}/review` | `planning.plans.approve` | مدير المبيعات، المدير العام |
| PUT | `/api/v1/planning/plans/{id:guid}/stops` | `planning.plans.manage` | المشرف الميداني، مدير المبيعات |
| POST | `/api/v1/planning/plans/{id:guid}/submit` | `planning.plans.manage` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/planning/reps/{repId:guid}/customers` | `planning.plans.manage` | المشرف الميداني، مدير المبيعات |
| GET | `/api/v1/planning/targets` | `planning.plans.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير العام |
| PUT | `/api/v1/planning/targets` | `planning.targets.manage` | المشرف الميداني، مدير المبيعات |
| POST | `/api/v1/planning/targets/copy` | `planning.targets.manage` | المشرف الميداني، مدير المبيعات |
| POST | `/api/v1/planning/targets/{id:guid}/approve` | `planning.plans.approve` | مدير المبيعات، المدير العام |

### `profit`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/profit/alerts` | `catalog.cost.read`<br/>`profitability.alerts.receive` | مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/profit/alerts/{id:guid}/ack` | `catalog.cost.read`<br/>`profitability.alerts.receive` | مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/channel-comparison` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/forecast` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/profit/forecast/run` | `catalog.cost.read`<br/>`profitability.alerts.receive` | مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/operations` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/operations/{sourceId:guid}` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/overview` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/parameters` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/profit/parameters/{key}` | `catalog.cost.read`<br/>`profitability.costparams.manage` | المدير المالي |
| GET | `/api/v1/profit/partner-mix` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/ranking` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/profit/recommendations` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/profit/recommendations/{id:guid}/accept` | `catalog.cost.read`<br/>`profitability.recommendations.decide` | مدير المبيعات، المدير العام |
| POST | `/api/v1/profit/recommendations/{id:guid}/dismiss` | `catalog.cost.read`<br/>`profitability.recommendations.decide` | مدير المبيعات، المدير العام |
| GET | `/api/v1/profit/target-integrity` | `catalog.cost.read`<br/>`profitability.reports.read` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |

### `sales`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/sales/credit-notes` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/customers/{id:guid}/open-invoices` | `sales.receivables.read` أو `sales.collections.create` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/customers/{id:guid}/statement` | `sales.receivables.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/invoices` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/invoices` | `sales.invoices.create` | مندوب المبيعات |
| GET | `/api/v1/sales/invoices/pending` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/invoices/{id:guid}` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/invoices/{id:guid}/approve` | `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/invoices/{id:guid}/cancel` | `sales.invoices.create` | مندوب المبيعات |
| POST | `/api/v1/sales/invoices/{id:guid}/credit-notes` | `sales.creditnotes.issue` | مدير المبيعات |
| POST | `/api/v1/sales/invoices/{id:guid}/reject` | `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/me/today` | `sales.invoices.create` | مندوب المبيعات |
| GET | `/api/v1/sales/overview` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/quote` | `sales.invoices.create` | مندوب المبيعات |
| GET | `/api/v1/sales/receipts` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/receipts` | `sales.collections.create` | مندوب المبيعات |
| GET | `/api/v1/sales/receipts/{id:guid}` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/receivables` | `sales.receivables.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/returns` | `sales.documents.read` | مندوب المبيعات، المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/returns` | `sales.returns.create` | مندوب المبيعات |
| POST | `/api/v1/sales/returns/{id:guid}/approve` | `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| POST | `/api/v1/sales/returns/{id:guid}/reject` | `governance.approvals.decide` | المشرف الميداني، مدير المبيعات، المدير المالي، المدير العام |
| GET | `/api/v1/sales/sell-catalog/{customerId:guid}` | `sales.invoices.create` | مندوب المبيعات |

### `staffing`

| الطريقة | المسار | الصلاحية المطلوبة | الأدوار التي تملكها أساسياً |
|---|---|---|---|
| GET | `/api/v1/staffing/board` | `org.teams.assign` | مدير المبيعات، المدير العام |
| GET | `/api/v1/staffing/history` | `org.teams.assign` | مدير المبيعات، المدير العام |
| PUT | `/api/v1/staffing/reps/{repId:guid}/team` | `org.teams.assign` | مدير المبيعات، المدير العام |
| PUT | `/api/v1/staffing/teams/{teamId:guid}/supervisor` | `org.teams.assign` | مدير المبيعات، المدير العام |

## 5. النقاط غير المحمية بصلاحية (مراجَعة)

| النوع | الطريقة | المسار | السبب |
|---|---|---|---|
| ذاتية | POST | `/api/v1/auth/change-password` | تغيير المستخدم كلمة مروره هو بعد إدخال الحالية. |
| عامة | GET | `/api/v1/auth/demo-accounts` | حسابات العرض: لا يُسجَّل المسار أصلاً خارج بيئة التطوير ودون تفعيل صريح. |
| عامة | POST | `/api/v1/auth/demo-login` | الدخول السريع لحسابات العرض: التطوير فقط بالشرط نفسه. |
| عامة | POST | `/api/v1/auth/login` | الدخول نفسه؛ محمي بحد 10 محاولات في الدقيقة وقفل الحساب بعد 5 محاولات فاشلة. |
| عامة | POST | `/api/v1/auth/logout` | إبطال توكن التجديد المقدَّم فقط؛ لا يكشف شيئاً ولا يمس جلسة غير صاحبه. |
| ذاتية | GET | `/api/v1/auth/me` | بيانات المستخدم نفسه وصلاحياته. |
| عامة | POST | `/api/v1/auth/refresh` | تجديد الجلسة بتوكن التجديد (Cookie محمية أو جسم الطلب في الهاتف) مع كشف إعادة الاستخدام. |
| نظام خارجي | GET | `/api/v1/external/batches` | عميل API خارجي بنطاق batches.read. |
| نظام خارجي | GET | `/api/v1/external/batches/{id:guid}` | عميل API خارجي بنطاق batches.read. |
| نظام خارجي | POST | `/api/v1/external/batches/{id:guid}/ack` | عميل API خارجي بنطاق batches.ack. |
| نظام خارجي | GET | `/api/v1/external/ping` | عميل API خارجي بمفتاحه؛ لا تقبل جلسة مستخدم. |
| ذاتية | GET | `/api/v1/field/attachments/{kind}/{id:guid}` | مرفق مصروف أو محضر عهدة؛ مقيد بنطاق المستخدم في قاعدة البيانات. تحسين مخطط في وحدة الميدان: صلاحية صريحة فوق النطاق. |
| ذاتية | GET | `/api/v1/gov/approvals` | طلبات الاعتماد التي قدّمها المستخدم أو تقع ضمن مستوى صلاحيته في الاعتماد؛ مقيدة في الاستعلام. |
| ذاتية | GET | `/api/v1/gov/approvals/stats` | أعداد الطلبات نفسها المقيدة أعلاه. |
| ذاتية | GET | `/api/v1/notify/alerts` | إشعارات المستخدم نفسه فقط. |
| ذاتية | POST | `/api/v1/notify/alerts/read-all` | تعليم إشعارات المستخدم نفسه مقروءة. |
| ذاتية | POST | `/api/v1/notify/alerts/{id:guid}/read` | تعليم إشعار يخص المستخدم نفسه (الاستعلام مقيد بصاحبه). |
| ذاتية | GET | `/api/v1/notify/notes/mine` | ملاحظات الأداء الموجهة للمستخدم نفسه. |
| ذاتية | POST | `/api/v1/notify/notes/{id:guid}/ack` | اطلاع المستخدم على ملاحظة موجهة إليه هو (الاستعلام مقيد بصاحبها). |
