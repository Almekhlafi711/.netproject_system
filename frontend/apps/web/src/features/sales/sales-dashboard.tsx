import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlarmClock, ArrowDownRight, ArrowUpRight, BarChart3, CircleDollarSign, Hourglass, Percent, ReceiptText, Scale, ShoppingCart, Undo2 } from "lucide-react";
import { Card, StatCard } from "../../components/ui/card";
import { AreaChart, DonutChart } from "../../components/ui/charts";
import { Skeleton, stagger } from "../../components/ui/motion";
import { PageHeader } from "../../components/ui/page-header";
import { useCanSeeCost } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { fmtDate, toIso, fmtCompact } from "../../lib/format";
import { money, sum, pct, qty, salesApi, type RankRow } from "./sales-api";

const presets = [
  { days: 7, label: "7 أيام" },
  { days: 30, label: "30 يوماً" },
  { days: 90, label: "90 يوماً" },
];

/** اختصار المبالغ الكبيرة للمحاور والبطاقات: 1.2M، 350K. */

/**
 * لوحة المبيعات (على طريقة Salesforce و SAP Analytics): الأداء مقارنة بالفترة السابقة، والمبيعات مقابل التحصيل يوماً بيوم،
 * ومزيج الدفع، وترتيب المناديب بالمبيعات والهامش، وأعلى الأصناف والعملاء، والذمم والمعلّق للاعتماد. الهامش لمن يملك
 * catalog.cost.read وحده (F3.13): الخادم لا يرسله للمندوب، فتختفي بطاقته وعموده.
 */
export function SalesDashboardScreen() {
  const { open } = useWorkspace();
  const seeCost = useCanSeeCost();
  const [days, setDays] = useState(30);
  const to = toIso(new Date());
  const from = toIso(new Date(Date.now() - (days - 1) * 864e5));
  const overview = useQuery({ queryKey: ["sales", "overview", days], queryFn: () => salesApi.overview(from, to), refetchInterval: 60_000 });
  const o = overview.data;
  const go = (screen: string, title: string) => open({ key: screen, screen, title });
  const delta = o && o.previousSales > 0 ? ((o.sales - o.previousSales) / o.previousSales) * 100 : null;

  return (
    <section className="space-y-5">
      <PageHeader title="لوحة المبيعات" breadcrumb={["المبيعات", "اللوحة"]} icon={<BarChart3 className="size-5" />}
        subtitle={o ? `من ${fmtDate(o.from)} إلى ${fmtDate(o.to)} · ضمن نطاق صلاحياتك` : "…"}
        actions={(
          <div className="flex rounded-lg bg-surface-alt p-0.5">
            {presets.map((p) => (
              <button key={p.days} onClick={() => setDays(p.days)} className={`rounded-md px-3 py-1.5 text-sm font-medium ${days === p.days ? "bg-surface shadow-sm" : "text-muted hover:text-fg"}`}>{p.label}</button>
            ))}
          </div>
        )} />

      {overview.isPending || !o ? (
        <div className="space-y-4"><Skeleton className="h-40 !rounded-2xl" /><div className="grid grid-cols-1 gap-4 lg:grid-cols-3"><Skeleton className="h-72 !rounded-xl lg:col-span-2" /><Skeleton className="h-72 !rounded-xl" /></div></div>
      ) : (
        <>
          <div className="hero-panel animate-in relative overflow-hidden rounded-2xl p-6 text-white shadow-card" style={{ background: "linear-gradient(135deg, var(--sr-header), var(--sr-header-2))" }}>
            <div className={`grid grid-cols-1 gap-6 ${seeCost ? "lg:grid-cols-[1.3fr_1fr_1fr_1fr]" : "lg:grid-cols-[1.3fr_1fr_1fr]"}`}>
              <div>
                <p className="text-sm text-white/60">صافي المبيعات</p>
                <p className="mt-1 text-4xl font-black tabular-nums">{sum(o.sales)} <span className="text-base font-semibold text-white/60">ر.ي</span></p>
                {delta !== null && (
                  <p className={`mt-2 inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-semibold ${delta >= 0 ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
                    {delta >= 0 ? <ArrowUpRight className="size-3.5" /> : <ArrowDownRight className="size-3.5" />}{pct(Math.abs(delta))} عن الفترة السابقة ({money(o.previousSales)})
                  </p>
                )}
              </div>
              {seeCost && o.margin !== undefined && <HeroStat label="الهامش الإجمالي" value={sum(o.margin)} sub={`${pct(o.marginPercent ?? 0)} من الصافي`} />}
              <HeroStat label="المحصَّل" value={sum(o.collected)} sub={`${pct(o.sales ? (o.collected / o.sales) * 100 : 0)} من المبيعات`} />
              <HeroStat label="الفواتير" value={o.invoices.toLocaleString("en-US")} sub={`متوسط ${sum(o.averageInvoice)}`} />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
            <StatCard style={stagger(0)} className="stagger" label="الذمم المستحقة" value={sum(o.receivables)} hint="ر.ي" icon={<Scale className="size-5" />} onClick={() => go("sales.receivables", "الذمم وأعمار الديون")} />
            <StatCard style={stagger(1)} className="stagger" label="متأخر السداد" value={sum(o.overdue)} hint={`${o.overdueCustomers} عميل`} icon={<AlarmClock className="size-5" />} tone="danger" onClick={() => go("sales.receivables", "الذمم وأعمار الديون")} />
            <StatCard style={stagger(2)} className="stagger" label="فواتير بانتظار الاعتماد" value={String(o.pendingInvoices)} icon={<Hourglass className="size-5" />} tone="warning" onClick={() => go("sales.approvals", "اعتمادات المبيعات")} />
            <StatCard style={stagger(3)} className="stagger" label="مرتجعات معلّقة" value={String(o.pendingReturns)} hint={`مرتجع مرحّل ${sum(o.returns)}`} icon={<Undo2 className="size-5" />} tone="info" onClick={() => go("sales.returns", "المرتجعات")} />
            <StatCard style={stagger(4)} className="stagger" label="نسبة الآجل" value={pct(o.sales ? (o.creditSales / o.sales) * 100 : 0)} hint={`${sum(o.creditSales)} ر.ي`} icon={<Percent className="size-5" />} />
          </div>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
            <Card className="lg:col-span-2">
              <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                <h3 className="font-bold">المبيعات مقابل التحصيل يومياً</h3>
                <div className="flex gap-4 text-xs text-muted">
                  <span className="flex items-center gap-1.5"><i className="h-0.5 w-4 rounded bg-[var(--sr-section-sales)]" />المبيعات</span>
                  <span className="flex items-center gap-1.5"><i className="h-0.5 w-4 rounded border-t-2 border-dashed border-[var(--sr-success)]" />التحصيل</span>
                </div>
              </div>
              <AreaChart data={o.daily.map((d) => ({ label: fmtDate(d.date, { day: "numeric", month: "short" }), value: d.sales }))} color="var(--sr-section-sales)" label="المبيعات" format={money}
                compare={{ values: o.daily.map((d) => d.collected), color: "var(--sr-success)", label: "التحصيل" }} height={250} />
            </Card>
            <Card>
              <h3 className="mb-4 font-bold">مزيج الدفع</h3>
              <DonutChart data={[{ label: "نقدي", value: o.cashSales }, { label: "آجل", value: o.creditSales }]} colors={["var(--sr-info)", "#8b5cf6"]} centerLabel="ر.ي" format={fmtCompact} />
              <h3 className="mb-2 mt-6 font-bold">حسب الفئة</h3>
              <ul className="space-y-2">
                {o.categories.slice(0, 6).map((c) => (
                  <li key={c.category}>
                    <div className="mb-0.5 flex justify-between text-xs"><span>{c.category}</span><span className="tabular-nums text-muted">{fmtCompact(c.sales)}{c.margin !== undefined && ` · هامش ${pct(c.sales ? (c.margin / c.sales) * 100 : 0)}`}</span></div>
                    <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className="h-full rounded-full bg-[var(--sr-section-sales)]" style={{ width: `${o.sales ? (c.sales / o.sales) * 100 : 0}%` }} /></div>
                  </li>
                ))}
              </ul>
            </Card>
          </div>

          <div className="grid grid-cols-1 gap-4 xl:grid-cols-3">
            <RankCard title="ترتيب المناديب" subtitle={seeCost ? "المبيعات وهامشها — المبيعات وحدها لا تكشف المندوب الخاسر" : "بالمبيعات في الفترة"} rows={o.topReps} icon={<ShoppingCart className="size-4" />} showMargin={seeCost} />
            <RankCard title="أعلى الأصناف" subtitle="بالقيمة والكمية" rows={o.topProducts} icon={<CircleDollarSign className="size-4" />} showQty />
            <RankCard title="أعلى العملاء" subtitle="بالمشتريات في الفترة" rows={o.topCustomers} icon={<ReceiptText className="size-4" />} showMargin={seeCost} />
          </div>
        </>
      )}
    </section>
  );
}

function HeroStat({ label, value, sub }: { label: string; value: string; sub: string }) {
  return (
    <div className="border-white/10 lg:border-s lg:ps-6">
      <p className="text-sm text-white/60">{label}</p>
      <p className="mt-1 text-2xl font-bold tabular-nums">{value}</p>
      <p className="text-xs text-white/50">{sub}</p>
    </div>
  );
}

function RankCard({ title, subtitle, rows, icon, showMargin, showQty }: { title: string; subtitle: string; rows: RankRow[]; icon: React.ReactNode; showMargin?: boolean; showQty?: boolean }) {
  const max = Math.max(...rows.map((r) => r.sales), 1);
  return (
    <Card>
      <h3 className="flex items-center gap-2 font-bold"><span className="text-primary">{icon}</span>{title}</h3>
      <p className="mb-4 text-xs text-muted">{subtitle}</p>
      <ol className="space-y-3">
        {rows.slice(0, 6).map((r, i) => {
          const marginPct = r.sales ? ((r.margin ?? 0) / r.sales) * 100 : 0;
          return (
            <li key={r.id} style={stagger(i)} className="stagger">
              <div className="mb-1 flex items-center gap-2 text-sm">
                <span className={`grid size-6 shrink-0 place-items-center rounded-full text-[11px] font-bold ${i === 0 ? "bg-accent text-white" : "bg-surface-alt text-muted"}`}>{i + 1}</span>
                <span className="min-w-0 flex-1 truncate font-medium">{r.name}</span>
                <b className="tabular-nums">{fmtCompact(r.sales)}</b>
              </div>
              <div className="ms-8 h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className="h-full rounded-full bg-[var(--sr-section-sales)] transition-all" style={{ width: `${(r.sales / max) * 100}%` }} /></div>
              <p className="ms-8 mt-0.5 text-[11px] text-muted">
                {showQty && `${qty(r.quantity)} وحدة · `}{r.count} {showQty ? "فاتورة" : "فاتورة"}
                {showMargin && <> · هامش <span className={marginPct < 15 ? "font-semibold text-danger" : "text-success"}>{pct(marginPct)}</span></>}
              </p>
            </li>
          );
        })}
        {rows.length === 0 && <li className="py-6 text-center text-sm text-faint">لا بيانات في الفترة</li>}
      </ol>
    </Card>
  );
}
