import { useState } from "react";
import { Info } from "lucide-react";
import { DateInput } from "../../components/ui/date-picker";
import { fmtDate, toIso } from "../../lib/format";
import { amount, operatingCosts, pct, type Statement } from "./profit-api";

const presets = [
  { days: 7, label: "7 أيام" },
  { days: 30, label: "30 يوماً" },
  { days: 90, label: "90 يوماً" },
];

/** فترة التقرير: اختصارات جاهزة أو مدى مخصص (من/إلى). */
export function usePeriod(initialDays = 30) {
  const [days, setDays] = useState<number | null>(initialDays);
  const [range, setRange] = useState({ from: toIso(new Date(Date.now() - (initialDays - 1) * 864e5)), to: toIso(new Date()) });
  const from = days ? toIso(new Date(Date.now() - (days - 1) * 864e5)) : range.from;
  const to = days ? toIso(new Date()) : range.to;
  return { days, from, to, setDays, setRange: (r: { from: string; to: string }) => { setDays(null); setRange(r); } };
}

export function PeriodPicker({ period }: { period: ReturnType<typeof usePeriod> }) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <div className="flex rounded-lg bg-surface-alt p-0.5">
        {presets.map((p) => (
          <button key={p.days} onClick={() => period.setDays(p.days)}
            className={`rounded-md px-3 py-1.5 text-sm font-medium ${period.days === p.days ? "bg-surface shadow-sm" : "text-muted hover:text-fg"}`}>{p.label}</button>
        ))}
      </div>
      <div className="flex items-center gap-1.5 text-sm">
        <DateInput value={period.from} max={period.to} onChange={(e) => period.setRange({ from: e.target.value, to: period.to })} className="!w-36" aria-label="من" />
        <span className="text-muted">←</span>
        <DateInput value={period.to} min={period.from} onChange={(e) => period.setRange({ from: period.from, to: e.target.value })} className="!w-36" aria-label="إلى" />
      </div>
    </div>
  );
}

export const periodText = (from: string, to: string) => `من ${fmtDate(from)} إلى ${fmtDate(to)}`;

/** سلسلة صافي الربح جدولاً: كل خطوة بقيمتها ونسبتها من صافي المبيعات، والمجاميع المرحلية بارزة. */
export function StatementTable({ s }: { s: Statement }) {
  const base = s.netSales || 1;
  const rows: { label: string; value: number; total?: boolean; hint?: string }[] = [
    { label: "إجمالي المبيعات", value: s.grossSales, total: true },
    { label: "الخصومات", value: s.discounts },
    { label: "الخصم التجاري للشركاء", value: s.tradeDiscount, hint: "نسبة الخصم المتفق عليها مع الموزع/الوكيل × قيمة الطلبية" },
    { label: "المرتجعات", value: s.returns },
    { label: "صافي المبيعات", value: s.netSales, total: true },
    { label: "تكلفة البضاعة المباعة", value: s.cogs, hint: "التكلفة المثبّتة على سطر الفاتورة لحظة البيع (BR-15)" },
    { label: "مجمل الربح", value: s.grossProfit, total: true },
    { label: "الوقود", value: s.fuel, hint: "المسافة × الاستهلاك × سعر الوقود" },
    { label: "إهلاك المركبة", value: s.depreciation, hint: "المسافة × معدل الإهلاك" },
    { label: "وقت المندوب", value: s.timeCost, hint: "مدة الزيارة × تكلفة الساعة" },
    { label: "تقدير ميداني (رحلات لم تُقفل)", value: s.fieldEstimate, hint: "يُستبدل بالفعلي عند إقفال الرحلة" },
    { label: "الحوافز الكمية", value: s.incentive, hint: "أعلى شريحة بلغتها كمية مسحوبات الشهر × صافي المسحوبات" },
    { label: "النقل والشحن", value: s.transport, hint: "تكلفة كل شحنة على الطلبيات التي نقلتها" },
    { label: "الترويج", value: s.promotion, hint: "تكلفة الحملة موزعة على أيامها" },
    { label: "تكلفة الائتمان والتأخر", value: s.creditCost, hint: "الدين × معدل رأس المال × مدته؛ والرصيد المتأخر يُحمَّل يومياً حتى يُسدَّد" },
    { label: "ربح المساهمة", value: s.contribution, total: true },
    { label: "الحصة الثابتة", value: s.fixedCost, hint: "الراتب والبدلات وإيجار المركبة ÷ أيام العمل" },
    { label: "حصة المشرف المباشر", value: s.supervision ?? s.structural, hint: "راتب المشرف ÷ عدد مناديبه ÷ أيام العمل" },
    { label: "حصة مدير المبيعات", value: s.management ?? 0, hint: "راتب المدير ÷ عدد مناديب الفرع ÷ أيام العمل" },
    { label: "الدعم التشغيلي للمنطقة", value: s.regionSupport ?? 0, hint: "مكتب المنطقة ومستودعها وخدماتها ÷ عدد مناديبها" },
    { label: "العمولة", value: s.commission },
    { label: "صافي الربح الحقيقي", value: s.netProfit, total: true },
  ].filter((r) => r.total || Math.round(r.value) !== 0);

  return (
    <table className="w-full text-sm">
      <tbody>
        {rows.map((r) => (
          <tr key={r.label} className={r.total ? "border-y border-line bg-surface-alt/60 font-bold" : ""}>
            <td className={`py-1.5 ${r.total ? "ps-2" : "ps-6 text-muted"}`}>
              <span className="flex items-center gap-1.5">{r.label}{r.hint && <span title={r.hint}><Info className="size-3 text-faint" /></span>}</span>
            </td>
            <td className={`py-1.5 text-end tabular-nums ${r.value < 0 && !r.total ? "text-danger/80" : r.total && r.value < 0 ? "text-danger" : ""}`}>{amount(r.value)}</td>
            <td className="w-20 py-1.5 pe-2 text-end text-xs tabular-nums text-faint">{pct((r.value / base) * 100)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** التكاليف التشغيلية مفصلة بأشرطة نسبية، مع نسبتها من صافي المبيعات. */
export function OperatingCostBars({ s }: { s: Statement }) {
  const costs = operatingCosts(s);
  const max = Math.max(...costs.map((c) => c.value), 1);
  return (
    <ul className="space-y-2.5">
      {costs.map((c) => (
        <li key={c.key}>
          <div className="mb-1 flex justify-between gap-2 text-xs">
            <span>{c.name}</span>
            <span className="tabular-nums text-muted">{amount(c.value)} · {pct(s.netSales ? (c.value / s.netSales) * 100 : 0)}</span>
          </div>
          <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt">
            <div className="h-full rounded-full bg-[var(--sr-section-profit)]" style={{ width: `${(c.value / max) * 100}%` }} />
          </div>
        </li>
      ))}
      <li className="flex justify-between border-t border-line pt-2 text-sm font-bold">
        <span>تكلفة الخدمة الإجمالية</span>
        <span className="tabular-nums">{amount(s.costToServe)} · {pct(s.netSales ? (s.costToServe / s.netSales) * 100 : 0)}</span>
      </li>
    </ul>
  );
}

export function MarginPill({ value }: { value: number }) {
  const tone = value < 0 ? "bg-danger-soft text-danger" : value < 5 ? "bg-warning-soft text-warning" : "bg-success-soft text-success";
  return <span className={`rounded-full px-2 py-0.5 text-xs font-bold tabular-nums ${tone}`}>{pct(value)}</span>;
}
