import { useMemo, useRef, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Activity, Boxes, CircleDollarSign, FileDown, FileSpreadsheet, Handshake, ListTree, Printer, Receipt, Scale, ScanSearch, Scale3d, TrendingDown,
  TrendingUp, Trophy, Wallet, type LucideIcon,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth, useCanSeeCost } from "../../lib/auth";
import { fmtDate, fmtMonth, fmtNumber, fmtMoney } from "../../lib/format";
import { buildCsv, buildXlsx, download, type CellKind, type Sheet } from "../../lib/xlsx";
import { printElement } from "../../lib/print";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { SelectInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import {
  channelInfo, dimensionInfo, forecastApi, forecastStatusInfo, causeLabel, profitApi, verdictInfo, type Dimension, type Statement,
} from "../profitability/profit-api";
import { PeriodPicker, periodText, usePeriod } from "../profitability/profit-common";
import { salesApi } from "../sales/sales-api";
import { financeApi } from "../field/finance-api";
import { inventoryApi, type BalanceRow } from "../inventory/inventory-api";
import { distributionApi, kindInfo } from "../distribution/distribution-api";

// ============================================================================
// مركز التقارير (FR-33): كل تقارير النظام في مكان واحد بحسب صلاحيات المستخدم ونطاق بياناته، بفترة يختارها، وتصدير إلى
// Excel (أرقام حقيقية قابلة للجمع) أو CSV أو طباعة. التقارير تُبنى من نقاط الاستعلام نفسها التي تعرضها الشاشات،
// فلا يختلف رقم في الملف المصدَّر عن رقمه في الشاشة.
// ============================================================================

type Value = string | number | null | undefined;
interface ReportColumn<T> { header: string; kind: CellKind; value: (row: T) => Value }
/** seeCost: يملك catalog.cost.read (F3.13)؛ الخادم لا يرسل التكلفة لغيره، فلا تظهر أعمدتها في الشاشة ولا في الملف المصدَّر. */
interface Context { from: string; to: string; dimension: Dimension; month?: string; seeCost: boolean }
interface Loaded<T> { rows: T[]; summary?: { label: string; value: string }[]; months?: string[]; month?: string; period?: string }

interface ReportDef<T = never> {
  id: string; group: string; title: string; description: string; icon: LucideIcon; permission: string;
  period?: boolean; dimension?: boolean; monthly?: boolean;
  columns: (ctx: Context) => ReportColumn<T>[];
  load: (ctx: Context) => Promise<Loaded<T>>;
}

const define = <T,>(d: ReportDef<T>) => d as unknown as ReportDef;

const statementLines: { key: keyof Statement; label: string; total?: boolean }[] = [
  { key: "grossSales", label: "إجمالي المبيعات" }, { key: "discounts", label: "الخصومات" }, { key: "returns", label: "المرتجعات" },
  { key: "netSales", label: "صافي المبيعات", total: true }, { key: "cogs", label: "تكلفة البضاعة المباعة" }, { key: "grossProfit", label: "مجمل الربح", total: true },
  { key: "tradeDiscount", label: "الخصم التجاري للشركاء" }, { key: "fuel", label: "الوقود" }, { key: "depreciation", label: "إهلاك المركبة" },
  { key: "timeCost", label: "وقت المندوب" }, { key: "fieldEstimate", label: "تقدير رحلات لم تُقفل" }, { key: "creditCost", label: "تكلفة الائتمان" },
  { key: "incentive", label: "الحوافز الكمية" }, { key: "transport", label: "النقل والشحن" }, { key: "promotion", label: "الترويج" },
  { key: "contribution", label: "هامش المساهمة", total: true }, { key: "fixedCost", label: "الحصة الثابتة" }, { key: "structural", label: "الحصة الهيكلية" },
  { key: "commission", label: "العمولة" }, { key: "netProfit", label: "صافي الربح", total: true },
];

const P = Permissions;

const reports: ReportDef[] = [
  define<{ label: string; current: number; previous: number; share: number; total: boolean }>({
    id: "profit.statement", group: "الربحية", title: "قائمة صافي الربح", icon: TrendingUp, permission: P.profitability.read, period: true,
    description: "سلسلة صافي الربح من إجمالي المبيعات حتى صافي الربح، مع المقارنة بالفترة السابقة المماثلة.",
    columns: () => [
      { header: "البند", kind: "text", value: (r) => r.label },
      { header: "الفترة الحالية", kind: "money", value: (r) => r.current },
      { header: "الفترة السابقة", kind: "money", value: (r) => r.previous },
      { header: "التغير", kind: "money", value: (r) => r.current - r.previous },
      { header: "% من صافي المبيعات", kind: "percent", value: (r) => r.share },
    ],
    load: async ({ from, to }) => {
      const o = await profitApi.overview({ from, to });
      const s = o.statement;
      const rows = statementLines
        .filter((l) => l.total || Math.round(s[l.key]) !== 0 || Math.round(o.previous[l.key]) !== 0)
        .map((l) => ({ label: l.label, current: s[l.key], previous: o.previous[l.key], share: s.netSales ? (s[l.key] / s.netSales) * 100 : 0, total: !!l.total }));
      return {
        rows, period: periodText(o.from, o.to),
        summary: [
          { label: "صافي المبيعات", value: fmtMoney(s.netSales) }, { label: "صافي الربح", value: fmtMoney(s.netProfit) },
          { label: "هامش صافي", value: `${fmtNumber(s.netMargin, 1)}%` }, { label: "فواتير خاسرة", value: `${o.lossInvoices} من ${o.invoices}` },
        ],
      };
    },
  }),
  define<{ name: string; kind: string | null; s: Statement; operations: number; salesRank: number; profitRank: number; insight: string | null }>({
    id: "profit.ranking", group: "الربحية", title: "الربحية حسب البعد", icon: Trophy, permission: P.profitability.read, period: true, dimension: true,
    description: "ترتيب المناديب أو العملاء أو الأصناف أو المراكز بصافي الربح لا بالمبيعات، مع فرق الترتيبين.",
    columns: ({ dimension }) => [
      { header: dimensionInfo[dimension].label, kind: "text", value: (r) => r.name },
      ...(["Center", "Partner", "Channel"].includes(dimension) ? [{ header: "القناة", kind: "text" as const, value: (r: { kind: string | null }) => r.kind && channelInfo[r.kind as keyof typeof channelInfo]?.label }] : []),
      { header: "صافي المبيعات", kind: "money", value: (r) => r.s.netSales },
      { header: "مجمل الربح", kind: "money", value: (r) => r.s.grossProfit },
      { header: "تكلفة الخدمة", kind: "money", value: (r) => r.s.costToServe },
      { header: "صافي الربح", kind: "money", value: (r) => r.s.netProfit },
      { header: "الهامش الصافي %", kind: "percent", value: (r) => r.s.netMargin },
      { header: "ترتيب المبيعات", kind: "int", value: (r) => r.salesRank },
      { header: "ترتيب الربح", kind: "int", value: (r) => r.profitRank },
      { header: "العمليات", kind: "int", value: (r) => r.operations },
      { header: "ملاحظة", kind: "text", value: (r) => r.insight },
    ],
    load: async ({ from, to, dimension }) => {
      const r = await profitApi.ranking(dimension, { from, to });
      return {
        rows: r.rows.map((x) => ({ name: x.name, kind: x.kind, s: x.statement, operations: x.operations, salesRank: x.salesRank, profitRank: x.profitRank, insight: x.insight })),
        period: periodText(r.from, r.to),
        summary: [
          { label: "عدد الصفوف", value: String(r.rows.length) }, { label: "صافي المبيعات", value: fmtMoney(r.total.netSales) },
          { label: "صافي الربح", value: fmtMoney(r.total.netProfit) }, { label: "خاسرون", value: String(r.rows.filter((x) => x.statement.netProfit < 0).length) },
        ],
      };
    },
  }),
  define<Awaited<ReturnType<typeof profitApi.operations>>["items"][number]>({
    id: "profit.losses", group: "الربحية", title: "العمليات الخاسرة", icon: TrendingDown, permission: P.profitability.read, period: true,
    description: "كل فاتورة أو زيارة أو طلبية انتهت بصافي ربح سالب بعد تحميل تكاليفها.",
    columns: () => [
      { header: "الرقم", kind: "text", value: (r) => r.number },
      { header: "التاريخ", kind: "text", value: (r) => r.date },
      { header: "القناة", kind: "text", value: (r) => channelInfo[r.channel].label },
      { header: "المندوب/الجهة", kind: "text", value: (r) => r.repName },
      { header: "العميل", kind: "text", value: (r) => r.customerName },
      { header: "صافي المبيعات", kind: "money", value: (r) => r.netSales },
      { header: "مجمل الربح", kind: "money", value: (r) => r.grossProfit },
      { header: "تكلفة الخدمة", kind: "money", value: (r) => r.costToServe },
      { header: "صافي الربح", kind: "money", value: (r) => r.netProfit },
      { header: "الهامش %", kind: "percent", value: (r) => r.margin },
    ],
    load: async ({ from, to }) => {
      const p = await profitApi.operations({ from, to, lossOnly: true, page: 1, pageSize: 500 });
      const loss = p.items.reduce((s, x) => s + x.netProfit, 0);
      return { rows: p.items, period: periodText(from, to), summary: [{ label: "عمليات خاسرة", value: String(p.totalCount) }, { label: "مجموع الخسارة", value: fmtMoney(loss) }] };
    },
  }),
  define<Awaited<ReturnType<typeof profitApi.integrity>>["rows"][number]>({
    id: "profit.integrity", group: "الربحية", title: "كشف تحايل الأهداف", icon: ScanSearch, permission: P.profitability.read, monthly: true,
    description: "إنجاز كل مندوب نقداً وبمزيج المنتجات، وأثر المزيج والأصناف والخصم على هامشه مقارنة بمرجع الشركة.",
    columns: () => [
      { header: "المندوب", kind: "text", value: (r) => r.repName },
      { header: "الفريق", kind: "text", value: (r) => r.teamName },
      { header: "الهدف", kind: "money", value: (r) => r.assessment.target },
      { header: "المحقق", kind: "money", value: (r) => r.assessment.actual },
      { header: "الإنجاز النقدي %", kind: "percent", value: (r) => r.assessment.cashAchievement },
      { header: "إنجاز المزيج %", kind: "percent", value: (r) => r.assessment.mixAchievement },
      { header: "الهامش المتوقع %", kind: "percent", value: (r) => r.assessment.expectedMargin },
      { header: "الهامش المحقق %", kind: "percent", value: (r) => r.assessment.realizedMargin },
      { header: "أثر الفئات", kind: "money", value: (r) => r.assessment.mixLoss },
      { header: "أثر الأصناف", kind: "money", value: (r) => r.assessment.itemLoss },
      { header: "أثر السعر/الخصم", kind: "money", value: (r) => r.assessment.priceLoss },
      { header: "الحكم", kind: "text", value: (r) => verdictInfo[r.assessment.verdict].label },
      { header: "الأسباب", kind: "text", value: (r) => r.assessment.reasons.join(" · ") },
    ],
    load: async ({ month }) => {
      const r = await profitApi.integrity(month);
      return {
        rows: r.rows, months: r.months, month: r.month, period: fmtMonth(r.month),
        summary: [
          { label: "مناديب مُعلَّمون", value: `${r.flagged} من ${r.rows.length}` }, { label: "هامش مرجعي", value: `${fmtNumber(r.benchmarkMargin, 1)}%` },
          { label: "خسارة المزيج", value: fmtMoney(r.lowMarginLoss) }, { label: "خسارة السعر", value: fmtMoney(r.priceLoss) },
        ],
      };
    },
  }),
  define<Awaited<ReturnType<typeof forecastApi.board>>["centers"][number]>({
    id: "profit.forecast", group: "الربحية", title: "توقعات صافي الربح", icon: Activity, permission: P.profitability.read,
    description: "اتجاه صافي الربح الأسبوعي لكل مركز ربحية وتوقعه للفترة القادمة وسبب التراجع.",
    columns: () => [
      { header: "المركز", kind: "text", value: (r) => r.centerName },
      { header: "القناة", kind: "text", value: (r) => channelInfo[r.centerKind].label },
      { header: "الحالة", kind: "text", value: (r) => forecastStatusInfo[r.status].label },
      { header: "صافي ربح الفترة", kind: "money", value: (r) => r.periodNetProfit },
      { header: "متوسط أسبوعي", kind: "money", value: (r) => r.weeklyAverage },
      { header: "الميل/أسبوع", kind: "money", value: (r) => r.slopePerWeek },
      { header: "المتوقع", kind: "money", value: (r) => r.forecastNetProfit },
      { header: "السبب الرئيس", kind: "text", value: (r) => causeLabel[r.primaryCause] },
      { header: "التفاصيل", kind: "text", value: (r) => r.causes.join(" · ") },
    ],
    load: async () => {
      const b = await forecastApi.board();
      return {
        rows: b.centers, period: b.analysisFrom && b.analysisTo ? `تحليل ${periodText(b.analysisFrom, b.analysisTo)} · أفق ${b.horizonDays} يوماً` : "لم يُشغَّل التحليل بعد",
        summary: [
          { label: "معرّضة للخسارة", value: String(b.atRisk) }, { label: "متراجعة", value: String(b.declining) },
          { label: "المتوقع إجمالاً", value: fmtMoney(b.forecastTotal) },
        ],
      };
    },
  }),
  define<Awaited<ReturnType<typeof forecastApi.channels>>["rows"][number]>({
    id: "profit.channels", group: "الربحية", title: "مفاضلة القنوات", icon: Scale3d, permission: P.profitability.read, period: true,
    description: "تكلفة خدمة كل شريك (موزع/وكيل) مقارنة بتكلفة تغطية سوقه بمناديب الشركة مباشرة.",
    columns: () => [
      { header: "الشريك", kind: "text", value: (r) => r.partnerName },
      { header: "النوع", kind: "text", value: (r) => channelInfo[r.kind].label },
      { header: "المنطقة", kind: "text", value: (r) => r.territoryName },
      { header: "صافي المبيعات", kind: "money", value: (r) => r.netSales },
      { header: "صافي الربح", kind: "money", value: (r) => r.netProfit },
      { header: "تكلفة الشريك %", kind: "percent", value: (r) => r.partnerCostPercent },
      { header: "تكلفة المباشر %", kind: "percent", value: (r) => r.directCostPercent },
      { header: "الفرق", kind: "money", value: (r) => r.difference },
      { header: "مناديب لازمون", kind: "decimal", value: (r) => r.repsNeeded },
      { header: "الحكم", kind: "text", value: (r) => r.verdict },
    ],
    load: async ({ from, to }) => {
      const c = await forecastApi.channels(from, to);
      return { rows: c.rows, period: periodText(c.from, c.to), summary: [{ label: "تكلفة القناة المباشرة", value: `${fmtNumber(c.directCostPercent, 1)}%` }, { label: "مبيعات مندوب شهرياً", value: fmtMoney(c.repMonthlySales) }] };
    },
  }),
  define<{ date: string; sales: number; collected: number; invoices: number }>({
    id: "sales.daily", group: "المبيعات والذمم", title: "المبيعات والتحصيل اليومي", icon: CircleDollarSign, permission: P.sales.read, period: true,
    description: "مبيعات كل يوم وعدد فواتيره وما حُصّل فيه.",
    columns: () => [
      { header: "التاريخ", kind: "text", value: (r) => r.date },
      { header: "المبيعات", kind: "money", value: (r) => r.sales },
      { header: "الفواتير", kind: "int", value: (r) => r.invoices },
      { header: "التحصيل", kind: "money", value: (r) => r.collected },
    ],
    load: async ({ from, to }) => {
      const o = await salesApi.overview(from, to);
      return {
        rows: o.daily, period: periodText(o.from, o.to),
        summary: [
          { label: "المبيعات", value: fmtMoney(o.sales) }, { label: "الفواتير", value: String(o.invoices) }, { label: "التحصيل", value: fmtMoney(o.collected) },
          { label: "المرتجعات", value: fmtMoney(o.returns) },
        ],
      };
    },
  }),
  define<Awaited<ReturnType<typeof salesApi.receivables>>["rows"][number]>({
    id: "sales.receivables", group: "المبيعات والذمم", title: "أعمار الديون", icon: Scale, permission: P.sales.receivablesRead,
    description: "رصيد كل عميل موزعاً على شرائح التأخير، ونسبة استخدام حده الائتماني (حتى اليوم).",
    columns: () => [
      { header: "الكود", kind: "text", value: (r) => r.code },
      { header: "العميل", kind: "text", value: (r) => r.name },
      { header: "المندوب", kind: "text", value: (r) => r.repName },
      { header: "الحد الائتماني", kind: "money", value: (r) => r.creditLimit },
      { header: "الرصيد", kind: "money", value: (r) => r.balance },
      { header: "غير مستحق", kind: "money", value: (r) => r.current },
      { header: "1-30", kind: "money", value: (r) => r.days1To30 },
      { header: "31-60", kind: "money", value: (r) => r.days31To60 },
      { header: "61-90", kind: "money", value: (r) => r.days61To90 },
      { header: "+90", kind: "money", value: (r) => r.over90 },
      { header: "أقصى تأخير (يوم)", kind: "int", value: (r) => r.maxDaysOverdue },
      { header: "استخدام الحد %", kind: "percent", value: (r) => r.utilization },
      { header: "آخر سداد", kind: "text", value: (r) => r.lastReceipt },
    ],
    load: async () => {
      const r = await salesApi.receivables();
      return {
        rows: r.rows, period: `حتى ${fmtDate(new Date())}`,
        summary: [
          { label: "إجمالي الذمم", value: fmtMoney(r.totals.total) }, { label: "المتأخر", value: fmtMoney(r.totals.overdue) },
          { label: "عملاء متأخرون", value: `${r.overdueCustomers} من ${r.customers}` }, { label: "تجاوزوا الحد", value: String(r.overLimit) },
        ],
      };
    },
  }),
  define<Awaited<ReturnType<typeof financeApi.expenses>>["items"][number]>({
    id: "field.expenses", group: "الميدان", title: "المصروفات الميدانية", icon: Receipt,
    permission: `${P.field.expensesCreate}|${P.field.trackingRead}|${P.governance.approvalsDecide}`, period: true,
    description: "مصروفات المناديب بفئاتها وحالة اعتمادها.",
    columns: () => [
      { header: "التاريخ", kind: "text", value: (r) => r.date },
      { header: "المندوب", kind: "text", value: (r) => r.repName },
      { header: "الفئة", kind: "text", value: (r) => r.category },
      { header: "المبلغ", kind: "decimal", value: (r) => r.amount },
      { header: "الوصف", kind: "text", value: (r) => r.description },
      { header: "الحالة", kind: "text", value: (r) => r.status },
      { header: "قرار", kind: "text", value: (r) => r.decidedByName },
    ],
    load: async ({ from, to }) => {
      const e = await financeApi.expenses({ from, to });
      return { rows: e.items, period: periodText(from, to), summary: [{ label: "معتمد", value: fmtNumber(e.approved) }, { label: "بانتظار الاعتماد", value: fmtNumber(e.pending) }] };
    },
  }),
  define<Awaited<ReturnType<typeof financeApi.closings>>[number]>({
    id: "field.closings", group: "الميدان", title: "الإغلاقات اليومية", icon: Wallet, permission: `${P.field.trackingRead}|${P.governance.approvalsDecide}`, period: true,
    description: "ملخص يوم كل مندوب: الزيارات والمبيعات والتحصيل والنقد المتوقع والفعلي وفرقه.",
    columns: () => [
      { header: "التاريخ", kind: "text", value: (r) => r.date },
      { header: "المندوب", kind: "text", value: (r) => r.repName },
      { header: "الزيارات", kind: "int", value: (r) => r.visits },
      { header: "المسافة كم", kind: "decimal", value: (r) => r.distanceKm },
      { header: "المبيعات", kind: "money", value: (r) => r.salesTotal },
      { header: "التحصيل النقدي", kind: "money", value: (r) => r.cashCollected },
      { header: "المصروفات", kind: "money", value: (r) => r.expensesTotal },
      { header: "النقد المتوقع", kind: "money", value: (r) => r.expectedCash },
      { header: "النقد الفعلي", kind: "money", value: (r) => r.actualCash },
      { header: "الفرق", kind: "decimal", value: (r) => r.cashVariance },
      { header: "الحالة", kind: "text", value: (r) => r.status },
    ],
    load: async ({ from, to }) => {
      const rows = await financeApi.closings({ from, to });
      return { rows, period: periodText(from, to), summary: [{ label: "إغلاقات", value: String(rows.length) }, { label: "بفروق نقدية", value: String(rows.filter((r) => Math.abs(r.cashVariance) > r.tolerance).length) }] };
    },
  }),
  define<Awaited<ReturnType<typeof inventoryApi.balances>>[number]>({
    id: "inventory.balances", group: "المخزون", title: "أرصدة المخزون", icon: Boxes, permission: P.inventory.read,
    description: "رصيد كل صنف في كل مستودع وسيارة، وبتكلفته وقيمته الحالية لمن يملك التكلفة.",
    columns: ({ seeCost }) => [
      { header: "الموقع", kind: "text", value: (r) => r.locationName },
      { header: "كود الصنف", kind: "text", value: (r) => r.productCode },
      { header: "الصنف", kind: "text", value: (r) => r.productName },
      { header: "الفئة", kind: "text", value: (r) => r.category },
      { header: "الوحدة", kind: "text", value: (r) => r.unit },
      { header: "الكمية", kind: "decimal", value: (r) => r.quantity },
      ...(seeCost ? [
        { header: "تكلفة الوحدة", kind: "decimal", value: (r) => r.unitCost },
        { header: "القيمة", kind: "money", value: (r) => r.value },
      ] satisfies ReportColumn<BalanceRow>[] : []),
    ],
    load: async ({ seeCost }) => {
      const rows = await inventoryApi.balances();
      const summary = [{ label: "أسطر", value: String(rows.length) }];
      if (seeCost) summary.push({ label: "القيمة الإجمالية", value: fmtMoney(rows.reduce((s, r) => s + (r.value ?? 0), 0)) });
      return { rows, period: `حتى ${fmtDate(new Date())}`, summary };
    },
  }),
  define<Awaited<ReturnType<typeof distributionApi.overview>>["partners"][number]>({
    id: "dist.partners", group: "الموزعون والوكلاء", title: "حسابات الشركاء", icon: Handshake, permission: P.distribution.read, period: true,
    description: "مسحوبات كل موزع ووكيل ومرتجعاته وتحصيله ورصيده والمتأخر منه.",
    columns: () => [
      { header: "الكود", kind: "text", value: (r) => r.code },
      { header: "الشريك", kind: "text", value: (r) => r.name },
      { header: "النوع", kind: "text", value: (r) => kindInfo[r.kind].label },
      { header: "الخصم التجاري %", kind: "percent", value: (r) => r.tradeDiscountPercent },
      { header: "الطلبيات", kind: "int", value: (r) => r.orders },
      { header: "المسحوبات", kind: "money", value: (r) => r.purchases },
      { header: "المرتجعات", kind: "money", value: (r) => r.returns },
      { header: "المحصّل", kind: "money", value: (r) => r.collected },
      { header: "الرصيد", kind: "money", value: (r) => r.balance },
      { header: "المتأخر", kind: "money", value: (r) => r.overdue },
      { header: "استخدام الحد %", kind: "percent", value: (r) => r.creditUsed },
    ],
    load: async ({ from, to }) => {
      const o = await distributionApi.overview(from, to);
      return { rows: o.partners, period: periodText(o.from, o.to), summary: [{ label: "المسحوبات", value: fmtMoney(o.purchases) }, { label: "الرصيد", value: fmtMoney(o.balance) }, { label: "المتأخر", value: fmtMoney(o.overdue) }] };
    },
  }),
];

const dimensionOptions: Dimension[] = ["Rep", "Customer", "Product", "Category", "Territory", "Team", "Branch", "Center", "Partner", "Channel"];
const PREVIEW_ROWS = 200;

function formatCell(kind: CellKind, v: Value): ReactNode {
  if (v == null || v === "") return <span className="text-faint">—</span>;
  if (typeof v !== "number") return v;
  if (kind === "percent") return `${fmtNumber(v, 1)}%`;
  if (kind === "money" || kind === "int") return <span className={v < 0 ? "text-danger" : ""}>{fmtNumber(v, 0)}</span>;
  return fmtNumber(v);
}

export function ReportsScreen({ params }: { params?: Record<string, string> }) {
  const { user } = useAuth();
  const seeCost = useCanSeeCost();
  // تقارير الربحية من نقاط /profit المغلقة دون catalog.cost.read (F3.13)، فلا تظهر لمن لا يملكها ولو مُنح قراءة الربحية
  const allowed = useMemo(() => reports.filter((r) => r.permission.split("|").some((p) => can(user, p)) && (!r.id.startsWith("profit.") || seeCost)), [user, seeCost]);
  const [activeId, setActiveId] = useState(params?.report && allowed.some((r) => r.id === params.report) ? params.report : allowed[0]?.id);
  const active = allowed.find((r) => r.id === activeId);
  const period = usePeriod(30);
  const [dimension, setDimension] = useState<Dimension>("Rep");
  const [month, setMonth] = useState<string | undefined>();
  const printRef = useRef<HTMLDivElement>(null);

  const ctx: Context = { from: period.from, to: period.to, dimension, month, seeCost };
  const data = useQuery({
    queryKey: ["reports", active?.id, active?.period ? [period.from, period.to] : null, active?.dimension ? dimension : null, active?.monthly ? month ?? "" : null],
    queryFn: () => active!.load(ctx),
    enabled: !!active,
    placeholderData: (p, q) => (q?.queryKey[1] === active?.id ? p : undefined),
  });
  const columns = active?.columns(ctx) ?? [];
  const rows = (data.data?.rows ?? []) as never[];

  const groups = useMemo(() => {
    const m = new Map<string, ReportDef[]>();
    allowed.forEach((r) => m.set(r.group, [...(m.get(r.group) ?? []), r]));
    return [...m.entries()];
  }, [allowed]);

  const sheet = (): Sheet | null => {
    if (!active || !data.data) return null;
    const title = active.dimension ? `${active.title} — ${dimensionInfo[dimension].plural}` : active.title;
    return {
      title,
      subtitle: [data.data.period, `أُعدّ ${fmtDate(new Date(), { day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" })} بواسطة ${user?.fullName ?? ""}`].filter(Boolean).join(" · "),
      columns: columns.map((c) => ({ header: c.header, kind: c.kind })),
      rows: rows.map((r) => columns.map((c) => c.value(r))),
    };
  };

  const fileBase = () => `${active?.id.replace(".", "-")}-${period.to}`;
  const exportAs = (kind: "xlsx" | "csv") => {
    const s = sheet();
    if (!s) return;
    download(kind === "xlsx" ? buildXlsx(s) : buildCsv(s), `${fileBase()}.${kind}`);
    toast.success(`صُدّر «${s.title}»`, `${s.rows.length} سجل · ${kind === "xlsx" ? "Excel" : "CSV"}`);
  };

  if (!allowed.length) {
    return <Card><EmptyState icon={<FileSpreadsheet className="size-6" />} title="لا تقارير متاحة لدورك" description="التقارير تظهر بحسب صلاحيات المستخدم." /></Card>;
  }

  return (
    <section className="space-y-5">
      <PageHeader
        title="مركز التقارير"
        icon={<FileSpreadsheet className="size-6" />}
        breadcrumb={["التقارير", "مركز التقارير"]}
        subtitle={`${allowed.length} تقريراً متاحاً لدورك ضمن نطاق بياناتك. اختر التقرير وفترته ثم صدّره إلى Excel أو اطبعه.`}
      />

      {/* قائمة التقارير تظهر حين يكون للدور أكثر من تقرير؛ التقرير الوحيد يأخذ العرض كاملاً */}
      <div className={`grid grid-cols-1 gap-5 ${allowed.length > 1 ? "lg:grid-cols-[17rem_1fr]" : ""}`}>
        <nav aria-label="قائمة التقارير" className={`space-y-4 ${allowed.length > 1 ? "" : "hidden"}`}>
          {groups.map(([group, items]) => (
            <div key={group}>
              <p className="mb-1.5 px-2 text-xs font-semibold text-muted">{group}</p>
              <div className="space-y-1">
                {items.map((r) => {
                  const Icon = r.icon;
                  const on = r.id === activeId;
                  return (
                    <button key={r.id} onClick={() => { setActiveId(r.id); setMonth(undefined); }}
                      className={`flex w-full items-center gap-2.5 rounded-lg px-3 py-2 text-start text-sm transition-colors ${on ? "bg-primary-soft font-semibold text-primary" : "text-fg hover:bg-surface-alt"}`}>
                      <Icon className="size-4 shrink-0" aria-hidden /> {r.title}
                    </button>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>

        {active && (
          <div ref={printRef} className="min-w-0 space-y-4">
            <Card>
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <h2 className="flex items-center gap-2 text-lg font-bold text-fg"><active.icon className="size-5 text-primary" aria-hidden /> {active.title}</h2>
                  <p className="mt-0.5 text-sm text-muted">{active.description}</p>
                  {data.data?.period && <p className="mt-1 text-xs font-medium text-faint">{data.data.period}</p>}
                </div>
                <div className="no-print flex flex-wrap gap-2">
                  <Button variant="primary" icon={<FileSpreadsheet className="size-4" />} disabled={!rows.length} onClick={() => exportAs("xlsx")}>Excel</Button>
                  <Button icon={<FileDown className="size-4" />} disabled={!rows.length} onClick={() => exportAs("csv")}>CSV</Button>
                  <Button icon={<Printer className="size-4" />} disabled={!rows.length} onClick={() => printElement(printRef.current)}>طباعة</Button>
                </div>
              </div>

              {(active.period || active.dimension || active.monthly) && (
                <div className="no-print mt-4 flex flex-wrap items-center gap-3 border-t border-line pt-4">
                  {active.period && <PeriodPicker period={period} />}
                  {active.dimension && (
                    <SelectInput value={dimension} onChange={(e) => setDimension(e.target.value as Dimension)} className="!w-44" aria-label="البعد"
                      options={dimensionOptions.map((d) => ({ value: d, label: `حسب ${dimensionInfo[d].label}` }))} />
                  )}
                  {active.monthly && data.data?.months && (
                    <div className="flex flex-wrap rounded-lg bg-surface-alt p-0.5">
                      {data.data.months.map((m) => (
                        <button key={m} onClick={() => setMonth(m)}
                          className={`rounded-md px-3 py-1.5 text-sm font-medium ${data.data?.month === m ? "bg-surface shadow-sm" : "text-muted hover:text-fg"}`}>{fmtMonth(m)}</button>
                      ))}
                    </div>
                  )}
                </div>
              )}

              {data.data?.summary && (
                <dl className="mt-4 grid grid-cols-2 gap-3 xl:grid-cols-4">
                  {data.data.summary.map((s) => (
                    <div key={s.label} className="rounded-lg bg-surface-alt px-3 py-2">
                      <dt className="text-xs text-muted">{s.label}</dt>
                      <dd className="mt-0.5 text-lg font-bold tabular-nums text-fg">{s.value}</dd>
                    </div>
                  ))}
                </dl>
              )}
            </Card>

            <Card padded={false} className="overflow-hidden">
              {data.isPending ? (
                <div className="space-y-2 p-4">{[0, 1, 2, 3, 4].map((i) => <Skeleton key={i} className="h-8" />)}</div>
              ) : data.error ? (
                <EmptyState icon={<ListTree className="size-6" />} title="تعذر إعداد التقرير" description={errorMessage(data.error)} />
              ) : !rows.length ? (
                <EmptyState icon={<ListTree className="size-6" />} title="لا بيانات في هذه الفترة" description="غيّر الفترة أو الفلتر." />
              ) : (
                <>
                  <div className={`max-h-[60vh] overflow-auto ${data.isFetching ? "opacity-60" : ""}`}>
                    <table className="w-full text-sm">
                      <thead className="sticky top-0 z-10 bg-surface-alt text-xs text-muted">
                        <tr>{columns.map((c) => <th key={c.header} className={`whitespace-nowrap px-3 py-2.5 font-semibold ${c.kind === "text" ? "text-start" : "text-end"}`}>{c.header}</th>)}</tr>
                      </thead>
                      <tbody className="divide-y divide-line">
                        {rows.slice(0, PREVIEW_ROWS).map((r, i) => {
                          const total = (r as { total?: boolean }).total;
                          return (
                            <tr key={i} className={total ? "bg-surface-alt/60 font-bold" : "hover:bg-surface-alt/50"}>
                              {columns.map((c) => (
                                <td key={c.header} className={`px-3 py-2 ${c.kind === "text" ? "max-w-xs truncate" : "text-end tabular-nums whitespace-nowrap"}`}
                                  title={c.kind === "text" ? String(c.value(r) ?? "") : undefined}>
                                  {formatCell(c.kind, c.value(r))}
                                </td>
                              ))}
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                  <p className="border-t border-line px-4 py-2 text-xs text-muted">
                    {rows.length > PREVIEW_ROWS ? `يُعرض أول ${PREVIEW_ROWS} من ${rows.length} سجلاً؛ الملف المصدَّر يحوي الكل.` : `${rows.length} سجلاً`}
                  </p>
                </>
              )}
            </Card>
          </div>
        )}
      </div>
    </section>
  );
}
