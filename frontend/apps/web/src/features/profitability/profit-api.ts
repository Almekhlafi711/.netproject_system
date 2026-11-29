import { api } from "../../lib/api";
import { fmtNumber, fmtMoney, fmtCompact } from "../../lib/format";
import type { WaterfallStep } from "../../components/ui/charts";

// أنواع واجهة الربحية (مطابقة لـ Profitability.Application في الخادم)

/** سلسلة صافي الربح: القيم موقّعة كما في الدفتر (الإيراد موجب والتكلفة سالبة). */
export interface Statement {
  grossSales: number; discounts: number; returns: number; netSales: number; cogs: number; grossProfit: number;
  fuel: number; depreciation: number; timeCost: number; fieldEstimate: number; creditCost: number; contribution: number;
  fixedCost: number; structural: number; commission: number; netProfit: number;
  /** مكونات قناة الموزعين والوكلاء (الجدول 3-5). */
  tradeDiscount: number; incentive: number; transport: number; promotion: number;
  /** تفصيل الحصة الهيكلية: المشرف المباشر + مدير المبيعات + الدعم التشغيلي للمنطقة. */
  supervision: number; management: number; regionSupport: number;
  grossMargin: number; netMargin: number; costToServe: number;
}

/** قناة البيع: مناديب الشركة، أو موزع، أو وكيل. */
export type Channel = "Direct" | "Distributor" | "Agent";

export interface Filter {
  from?: string; to?: string; branchId?: string; teamId?: string; repId?: string; customerId?: string; productId?: string; territoryId?: string; category?: string;
  /** Direct أو Distributor أو Agent، أو Partner للموزعين والوكلاء معاً. */
  channel?: Channel | "Partner"; partnerId?: string;
}

export interface Overview {
  from: string; to: string; statement: Statement; previous: Statement; invoices: number; lossInvoices: number; customers: number;
  visitsWithoutSale: number; estimatedShare: number; openAlerts: number;
  trend: { date: string; netSales: number; grossProfit: number; netProfit: number }[];
  costs: { key: string; name: string; amount: number }[];
}

export type Dimension = "Rep" | "Customer" | "Product" | "Category" | "Territory" | "Team" | "Branch" | "Center" | "Partner" | "Channel";

export interface RankRow {
  id: string | null; name: string; statement: Statement; operations: number; salesRank: number; profitRank: number; insight: string | null;
  /** في أبعاد المراكز والشركاء والقنوات: قناة الصف. */
  kind: Channel | null;
}
export interface Ranking { dimension: Dimension; from: string; to: string; total: Statement; rows: RankRow[] }

export type OperationSource = "Invoice" | "Return" | "Visit" | "Trip" | "PartnerOrder" | "PartnerReturn" | "Shipment" | "Promotion" | "Collection" | "Day" | "CreditNote";

export interface OperationRow {
  sourceId: string; source: OperationSource; number: string; date: string; repName: string; customerName: string | null;
  netSales: number; grossProfit: number; costToServe: number; netProfit: number; margin: number; estimated: boolean; channel: Channel;
}

export interface EntryView {
  id: string; component: string; componentName: string; amount: number; productName: string | null; quantity: number; basis: string | null;
  parameters: string[]; isEstimate: boolean; createdAtUtc: string;
}

export interface AlertView {
  id: string; invoiceId: string; invoiceNumber: string; date: string; repName: string; customerName: string; netSales: number; netProfit: number;
  reasons: string; createdAtUtc: string; acknowledgedAtUtc: string | null; acknowledgedByName: string | null;
}

export interface OperationDetail {
  sourceId: string; source: OperationRow["source"]; number: string; date: string; repName: string; customerName: string | null; territoryName: string | null;
  statement: Statement; estimated: boolean; channel: Channel; partnerName: string | null;
  lines: { productId: string | null; productName: string; category: string | null; quantity: number; statement: Statement }[];
  entries: EntryView[];
  parameters: { token: string; key: string; name: string; unit: string; value: number; effectiveFrom: string; effectiveTo: string | null }[];
  alert: AlertView | null;
}

export interface ParameterVersion { id: string; value: number; effectiveFrom: string; effectiveTo: string | null; setByName: string; note: string | null; setAtUtc: string }
export interface CostParameter {
  key: string; name: string; unit: string; nature: "Variable" | "Fixed" | "Structural" | "Capital" | "Estimation"; basis: string; default: number;
  current: ParameterVersion | null; upcoming: ParameterVersion | null; entriesUsingCurrent: number; history: ParameterVersion[];
}

interface Page<T> { items: T[]; totalCount: number; page: number; pageSize: number }

// ---------- التنبؤ والتوصيات ومفاضلة القنوات (FR-29..32) ----------

export type ForecastStatus = "AtRisk" | "Declining" | "Stable" | "Improving" | "InsufficientData";
export type DeclineCause = "None" | "Volume" | "Mix" | "RouteCost" | "Credit" | "Returns";

export interface IndicatorTrend { key: string; name: string; unit: string; average: number; slopePerWeek: number; worsening: boolean; impactOverHorizon: number }

export interface ForecastView {
  id: string; centerKind: Channel; centerId: string; centerName: string; teamId: string | null; status: ForecastStatus; periodNetProfit: number;
  weeklyAverage: number; slopePerWeek: number; forecastNetProfit: number; primaryCause: DeclineCause; causes: string[];
  series: { week: string; netSales: number; netProfit: number }[]; indicators: IndicatorTrend[]; alerted: boolean;
  /** بعد كم يوماً يتحول إلى خسارة صافية إن استمر النمط (0 = خاسر الآن، null = لا يتحول). */
  daysToLoss: number | null;
  /** النمط الخفي: مبيعات تتصاعد ظاهرياً والربحية تتآكل من تحتها. */
  pattern: string | null;
}

export interface ForecastBoard {
  runAtUtc: string | null; analysisFrom: string | null; analysisTo: string | null; analysisDays: number; horizonDays: number; centers: ForecastView[];
  atRisk: number; declining: number; insufficient: number; forecastTotal: number;
}

export type RecommendationAction = "RouteAdjustment" | "StrategicQuota" | "CreditFreeze" | "TermsReview";
export type RecommendationStatus = "Proposed" | "Submitted" | "Applied" | "Dismissed" | "Rejected";

export interface RecommendationView {
  id: string; centerKind: Channel; centerId: string; centerName: string; action: RecommendationAction; cause: DeclineCause; title: string; rationale: string;
  expectedMonthlyImpact: number; parameters: Record<string, unknown>; status: RecommendationStatus; createdAtUtc: string; reviewedByName: string | null;
  reviewedAtUtc: string | null; dismissReason: string | null; decidedByName: string | null; decidedAtUtc: string | null; decisionNote: string | null; appliedResult: string | null;
}

export interface OptionLine { key: string; name: string; amount: number; basis: string }

export interface ChannelCostRow {
  partnerId: string; partnerName: string; kind: Channel; territoryId: string | null; territoryName: string | null; grossSales: number; netSales: number; netProfit: number;
  partnerCost: number; partnerCostPercent: number; directCostPercent: number; directCost: number; difference: number; repsNeeded: number; basis: string; verdict: string;
  /** تكلفة البضاعة (واحدة في الخيارين). */
  cogs: number; partnerOption: OptionLine[]; directOption: OptionLine[]; directNetProfit: number; repsToHire: number;
  /** صافي ربح خيار المناديب − صافي ربح الشريك. */
  profitGap: number; decision: string; winner: "Direct" | "Partner" | "Even" | "None";
}

// ---------- كشف حقيقة هوامش الشركاء ----------

export type MixVerdict = "LowMarginPull" | "Watch" | "Balanced";

export interface CategoryShare { category: string; share: number; companyShare: number; margin: number; strategic: boolean; grossSales: number }

export interface MixAssessment {
  grossSales: number; netSales: number; actualMargin: number; mixMargin: number; benchmarkMargin: number; mixLoss: number; strategicShare: number;
  companyStrategicShare: number; verdict: MixVerdict; reasons: string[]; categories: CategoryShare[];
}

export interface PartnerMixRow { partnerId: string; partnerName: string; kind: Channel; territoryName: string | null; assessment: MixAssessment }

export interface PartnerMixReport {
  from: string; to: string; benchmarkMargin: number; categories: { category: string; margin: number; share: number; strategic: boolean }[];
  rows: PartnerMixRow[]; flagged: number; mixLoss: number;
}

export const mixVerdictInfo: Record<MixVerdict, { label: string; tone: "red" | "amber" | "green" }> = {
  LowMarginPull: { label: "يسحب الأصناف ضعيفة الهامش", tone: "red" },
  Watch: { label: "للمتابعة", tone: "amber" },
  Balanced: { label: "مزيج متوازن", tone: "green" },
};

export interface ChannelComparison { from: string; to: string; directCostPercent: number; repMonthlySales: number; rows: ChannelCostRow[] }

export const forecastApi = {
  board: () => api.get<ForecastBoard>("/api/v1/profit/forecast"),
  run: () => api.post<{ centers: number; atRisk: number; declining: number; insufficient: number; alerts: number; newRecommendations: number }>("/api/v1/profit/forecast/run"),
  recommendations: (status?: RecommendationStatus) => api.get<RecommendationView[]>(`/api/v1/profit/recommendations${status ? `?status=${status}` : ""}`),
  accept: (id: string) => api.post<void>(`/api/v1/profit/recommendations/${id}/accept`),
  dismiss: (id: string, reason: string) => api.post<void>(`/api/v1/profit/recommendations/${id}/dismiss`, { reason }),
  channels: (from?: string, to?: string) => api.get<ChannelComparison>(`/api/v1/profit/channel-comparison?${qs({ from, to })}`),
  partnerMix: (from?: string, to?: string) => api.get<PartnerMixReport>(`/api/v1/profit/partner-mix?${qs({ from, to })}`),
};

export const forecastStatusInfo: Record<ForecastStatus, { label: string; tone: "red" | "amber" | "slate" | "green" | "blue" }> = {
  AtRisk: { label: "يتجه للخسارة", tone: "red" },
  Declining: { label: "يتراجع", tone: "amber" },
  Stable: { label: "مستقر", tone: "slate" },
  Improving: { label: "يتحسن", tone: "green" },
  InsufficientData: { label: "بيانات غير كافية", tone: "blue" },
};

export const causeLabel: Record<DeclineCause, string> = {
  None: "—", Volume: "حجم المبيعات", Mix: "مزيج المنتجات والهامش", RouteCost: "تكلفة المسار والخدمة", Credit: "الائتمان وسرعة التحصيل", Returns: "المرتجعات",
};

export const actionInfo: Record<RecommendationAction, { label: string; tone: "violet" | "blue" | "amber" | "red" }> = {
  RouteAdjustment: { label: "تعديل المسار", tone: "blue" },
  StrategicQuota: { label: "حصص الأصناف الاستراتيجية", tone: "violet" },
  CreditFreeze: { label: "تجميد البيع الآجل", tone: "red" },
  TermsReview: { label: "مراجعة شروط الشريك", tone: "amber" },
};

export const recommendationStatusInfo: Record<RecommendationStatus, { label: string; tone: "amber" | "blue" | "green" | "slate" | "red" }> = {
  Proposed: { label: "بانتظار مراجعتك", tone: "amber" },
  Submitted: { label: "بانتظار الاعتماد", tone: "blue" },
  Applied: { label: "معتمدة ومطبقة", tone: "green" },
  Dismissed: { label: "مرفوضة", tone: "slate" },
  Rejected: { label: "رفضها المعتمِد", tone: "red" },
};

// ---------- كشف تحايل الأهداف (FR-28) ----------

export type Verdict = "Gaming" | "Discounting" | "Watch" | "Balanced" | "Behind" | "NotStarted";

export interface TargetCategory {
  category: string; target: number; actual: number; achievement: number; targetShare: number; actualShare: number; margin: number; repMargin: number; inTarget: boolean;
}

export interface TargetAssessment {
  target: number; actual: number; cashAchievement: number; mixAchievement: number; gap: number;
  /** هامش مزيج الهدف ← هامش مزيج الفئات ← هامش مزيج الأصناف ← الهامش المحقق. */
  expectedMargin: number; mixMargin: number; itemMargin: number; realizedMargin: number;
  /** أثر كل خطوة بالريال: الفئات، والأصناف داخل الفئات، والسعر/الخصم. */
  mixLoss: number; itemLoss: number; priceLoss: number;
  discountRate: number; offTargetShare: number; verdict: Verdict; reasons: string[]; categories: TargetCategory[]; flagged: boolean;
}

export interface IntegrityRow { targetId: string; repId: string; repName: string; teamId: string | null; teamName: string | null; approved: boolean; assessment: TargetAssessment }

export interface IntegrityReport {
  month: string; from: string; to: string; elapsed: number; isCurrent: boolean; months: string[]; benchmarkMargin: number; benchmarkDiscount: number;
  margins: { category: string; netSales: number; margin: number }[]; rows: IntegrityRow[]; flagged: number; lowMarginLoss: number; priceLoss: number;
}

const qs = (f: object) => {
  const p = new URLSearchParams();
  Object.entries(f as Record<string, unknown>).forEach(([k, v]) => { if (v !== undefined && v !== "" && v !== null) p.set(k, String(v)); });
  return p.toString();
};

export const profitApi = {
  overview: (f: Filter) => api.get<Overview>(`/api/v1/profit/overview?${qs(f)}`),
  ranking: (dimension: Dimension, f: Filter) => api.get<Ranking>(`/api/v1/profit/ranking?${qs({ ...f, dimension })}`),
  operations: (f: Filter & { lossOnly?: boolean; search?: string; page: number; pageSize: number }) =>
    api.get<Page<OperationRow>>(`/api/v1/profit/operations?${qs(f)}`),
  operation: (id: string) => api.get<OperationDetail>(`/api/v1/profit/operations/${id}`),
  alerts: (openOnly: boolean) => api.get<{ open: number; total: number; openLoss: number; items: AlertView[] }>(`/api/v1/profit/alerts?openOnly=${openOnly}`),
  acknowledge: (id: string) => api.post<void>(`/api/v1/profit/alerts/${id}/ack`),
  parameters: () => api.get<CostParameter[]>("/api/v1/profit/parameters"),
  integrity: (month?: string) => api.get<IntegrityReport>(`/api/v1/profit/target-integrity${month ? `?month=${month}` : ""}`),
  setParameter: (key: string, value: number, effectiveFrom: string, note?: string) =>
    api.post<string>(`/api/v1/profit/parameters/${key}`, { value, effectiveFrom, note }),
};

// ---------- عرض ----------

/** المبالغ لأقرب ريال في التقارير. */
export const amount = fmtMoney;
export const pct = (n: number | null | undefined) => (n == null ? "—" : `${fmtNumber(n, 1)}%`);
export const compact = fmtCompact;

/** التكاليف التشغيلية (خدمة العميل) بعد البضاعة، مفصلة كما في نموذج الاحتساب (الجدول 3-4). */
export const operatingCosts = (s: Statement) => [
  { key: "fuel", name: "الوقود", value: -s.fuel },
  { key: "depreciation", name: "إهلاك المركبة", value: -s.depreciation },
  { key: "time", name: "وقت المندوب", value: -s.timeCost },
  { key: "estimate", name: "تقدير لرحلات لم تُقفل", value: -s.fieldEstimate },
  { key: "credit", name: "تكلفة الائتمان", value: -s.creditCost },
  { key: "fixed", name: "الحصة الثابتة (راتب وبدلات ومركبة)", value: -s.fixedCost },
  { key: "supervision", name: "حصة المشرف المباشر", value: -(s.supervision ?? s.structural) },
  { key: "management", name: "حصة مدير المبيعات", value: -(s.management ?? 0) },
  { key: "region", name: "الدعم التشغيلي للمنطقة", value: -(s.regionSupport ?? 0) },
  { key: "commission", name: "العمولة", value: -s.commission },
  { key: "incentive", name: "الحوافز الكمية للشركاء", value: -s.incentive },
  { key: "transport", name: "النقل والشحن", value: -s.transport },
  { key: "promotion", name: "الترويج", value: -s.promotion },
].filter((c) => Math.round(c.value) !== 0);

/** مجموعة تكاليف تشغيلية بمكوناتها (القيم سالبة كما في القيود). */
export interface CostGroup { key: string; name: string; value: number; parts: { name: string; value: number }[] }

/**
 * التكاليف التشغيلية في أربع مجموعات يفهمها المدير بنظرة: الميدان، قناة الشركاء، الائتمان، الرواتب والحصص الهيكلية.
 * المجموعة الفارغة والمكوّن الصفري لا يُعرضان؛ ومجموعها مع مجمل الربح يساوي صافي الربح بالضبط.
 */
export function costGroups(s: Statement): CostGroup[] {
  const groups = [
    { key: "field", name: "تكاليف الميدان", parts: [
      { name: "الوقود", value: s.fuel }, { name: "إهلاك المركبة", value: s.depreciation }, { name: "وقت المندوب", value: s.timeCost },
      { name: "تقدير لرحلات لم تُقفل", value: s.fieldEstimate },
    ] },
    { key: "channel", name: "تكاليف قناة الشركاء", parts: [
      { name: "الحوافز الكمية", value: s.incentive }, { name: "النقل والشحن", value: s.transport }, { name: "الترويج", value: s.promotion },
    ] },
    { key: "credit", name: "تكلفة الائتمان", parts: [{ name: "تمويل الآجل وأعمار الديون", value: s.creditCost }] },
    { key: "structure", name: "الرواتب والحصص الهيكلية", parts: [
      { name: "الحصة الثابتة (راتب وبدلات ومركبة)", value: s.fixedCost }, { name: "حصة المشرف المباشر", value: s.supervision ?? s.structural },
      { name: "حصة مدير المبيعات", value: s.management ?? 0 }, { name: "الدعم التشغيلي للمنطقة", value: s.regionSupport ?? 0 },
      { name: "العمولة", value: s.commission },
    ] },
  ];
  return groups
    .map((g) => {
      const parts = g.parts.filter((x) => Math.round(x.value) !== 0);
      return { ...g, parts, value: parts.reduce((sum, x) => sum + x.value, 0) };
    })
    .filter((g) => g.parts.length > 0);
}

/**
 * سلسلة الربح للوحة: من مجمل الربح إلى صافي الربح عبر مجموعات التكاليف الأربع. تبدأ من المجمل لا من المبيعات لأن
 * المبيعات والبضاعة أكبر بعشرات المرات فتختفي التكاليف في المقياس — وهي الحقيقة التي تريد اللوحة إظهارها.
 */
export function profitChain(s: Statement): WaterfallStep[] {
  return [
    { label: "مجمل الربح", value: s.grossProfit, total: true },
    ...costGroups(s).map((g) => ({ label: g.name, value: g.value })),
    { label: "صافي الربح", value: s.netProfit, total: true },
  ];
}

export const dimensionInfo: Record<Dimension, { label: string; plural: string; filterKey: keyof Filter }> = {
  Team: { label: "الفريق", plural: "الفرق", filterKey: "teamId" },
  Territory: { label: "المنطقة", plural: "المناطق", filterKey: "territoryId" },
  Rep: { label: "المندوب", plural: "المناديب", filterKey: "repId" },
  Customer: { label: "العميل", plural: "العملاء", filterKey: "customerId" },
  Product: { label: "الصنف", plural: "الأصناف", filterKey: "productId" },
  Category: { label: "الفئة", plural: "الفئات", filterKey: "category" },
  Branch: { label: "الفرع", plural: "الفروع", filterKey: "branchId" },
  Center: { label: "مركز الربحية", plural: "مراكز الربحية", filterKey: "repId" },
  Partner: { label: "الشريك", plural: "الموزعون والوكلاء", filterKey: "partnerId" },
  Channel: { label: "القناة", plural: "القنوات", filterKey: "channel" },
};

export const channelInfo: Record<Channel, { label: string; plural: string; tone: "blue" | "violet" | "amber" }> = {
  Direct: { label: "مندوب", plural: "مناديب الشركة", tone: "blue" },
  Distributor: { label: "موزع", plural: "الموزعون", tone: "violet" },
  Agent: { label: "وكيل", plural: "الوكلاء", tone: "amber" },
};

/** مرشح صف بُعد: مركز الربحية مندوب أو شريك بحسب قناته، والقناة بنوعها، والفئة باسمها. */
export function filterOf(dimension: Dimension, row: Pick<RankRow, "id" | "name" | "kind">): Filter {
  if (dimension === "Channel") return row.kind ? { channel: row.kind } : {};
  if (dimension === "Center") return row.kind && row.kind !== "Direct" ? (row.id ? { partnerId: row.id } : {}) : row.id ? { repId: row.id } : {};
  if (dimension === "Category") return { category: row.name };
  return row.id ? { [dimensionInfo[dimension].filterKey]: row.id } : {};
}

export const verdictInfo: Record<Verdict, { label: string; tone: "red" | "amber" | "violet" | "green" | "slate" | "blue"; hint: string }> = {
  Gaming: { label: "بلغ الهدف بأصناف منخفضة الهامش", tone: "red", hint: "أنجز الهدف النقدي على حساب مزيج المنتجات أو بالأصناف الرخيصة داخل الفئات" },
  Discounting: { label: "بلغ الهدف بخصومات مرتفعة", tone: "violet", hint: "خصمه أعلى من متوسط الشركة وأثّر في هامشه" },
  Watch: { label: "للمتابعة", tone: "amber", hint: "إشارة تستحق النظر دون أن تبلغ حد الحكم" },
  Balanced: { label: "إنجاز متوازن", tone: "green", hint: "الإنجاز النقدي يوافق مزيج الهدف وهامشه" },
  Behind: { label: "دون الهدف", tone: "slate", hint: "لم يبلغ الهدف النقدي (أو وتيرته)" },
  NotStarted: { label: "لم يبدأ", tone: "slate", hint: "الشهر لم يبدأ بعد" },
};

export const natureInfo: Record<CostParameter["nature"], { label: string; tone: "blue" | "violet" | "amber" | "green" | "slate"; hint: string }> = {
  Variable: { label: "متغيرة", tone: "blue", hint: "تتغير مع كل رحلة وزيارة: الوقود والإهلاك ووقت المندوب" },
  Fixed: { label: "ثابتة", tone: "violet", hint: "شهرية لكل مندوب، توزَّع على أيام العمل ثم على زيارات اليوم" },
  Structural: { label: "هيكلية", tone: "amber", hint: "حصص الإشراف والإدارة والمنطقة والعمولات" },
  Capital: { label: "رأس المال", tone: "green", hint: "تكلفة تمويل البيع الآجل والديون المتأخرة" },
  Estimation: { label: "تقدير لحظي", tone: "slate", hint: "تُحمَّل لحظة البيع وتُستبدل بالفعلي عند إقفال الرحلة" },
};

export const sourceInfo: Record<OperationRow["source"], { label: string; tone: "blue" | "red" | "amber" | "slate" | "violet" }> = {
  Invoice: { label: "فاتورة", tone: "blue" },
  Return: { label: "مرتجع", tone: "red" },
  Visit: { label: "زيارة بلا بيع", tone: "amber" },
  Trip: { label: "رحلة", tone: "slate" },
  Day: { label: "يوم بلا تتبع", tone: "slate" },
  PartnerOrder: { label: "طلبية شريك", tone: "violet" },
  PartnerReturn: { label: "مرتجع شريك", tone: "red" },
  Shipment: { label: "شحنة", tone: "slate" },
  Promotion: { label: "حملة ترويج", tone: "amber" },
  Collection: { label: "تصحيح ائتمان", tone: "blue" },
  CreditNote: { label: "إشعار دائن", tone: "red" },
};
