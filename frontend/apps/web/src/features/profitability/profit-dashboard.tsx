import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, Coins, Eye, Hourglass, ListTree, ReceiptText, Scale, TrendingDown, TrendingUp, Wallet } from "lucide-react";
import { Card, StatCard } from "../../components/ui/card";
import { SignedBarChart, WaterfallChart } from "../../components/ui/charts";
import { SummaryList } from "../../components/ui/detail";
import { Skeleton, stagger } from "../../components/ui/motion";
import { Drawer } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Badge } from "../../components/ui/fields";
import { useWorkspace } from "../../workspace/workspace";
import { fmtDate } from "../../lib/format";
import { amount, channelInfo, compact, costGroups, forecastApi, pct, profitApi, profitChain, type CostGroup, type Dimension, type ForecastView, type RankRow, type Statement } from "./profit-api";
import { PeriodPicker, periodText, usePeriod } from "./profit-common";

/**
 * لوحة صافي الربح الحقيقي (FR-25، القسم 3.3.5) بترتيب يجيب عن سؤالين فقط: ما الربح الحقيقي؟ وما الذي يحتاج انتباهي الآن؟
 * 1) أربعة مؤشرات، 2) فخ المبيعات الخادعة والإنذار المبكر، 3) سلسلة الربح بمجموعات التكاليف الأربع واتجاهه اليومي.
 * التفصيل عند الطلب: مكونات كل تكلفة في لوحة جانبية، والتقسيم حسب الفريق والمنطقة والعميل في «تحليل الربحية».
 */
export function ProfitDashboardScreen() {
  const { open } = useWorkspace();
  const period = usePeriod(30);
  const f = { from: period.from, to: period.to };
  const overview = useQuery({ queryKey: ["profit", "overview", f], queryFn: () => profitApi.overview(f), refetchInterval: 60_000 });
  const centers = useQuery({ queryKey: ["profit", "ranking", "Center", f], queryFn: () => profitApi.ranking("Center", f) });
  const forecast = useQuery({ queryKey: ["profit", "forecast"], queryFn: forecastApi.board });
  const [costsOpen, setCostsOpen] = useState(false);

  const o = overview.data;
  const s = o?.statement;
  const delta = o && o.previous.netProfit !== 0 ? ((o.statement.netProfit - o.previous.netProfit) / Math.abs(o.previous.netProfit)) * 100 : null;
  const go = (screen: string, title: string, params?: Record<string, string>) => open({ key: params ? `${screen}:${JSON.stringify(params)}` : screen, screen, title, params });

  return (
    <section className="space-y-5">
      <PageHeader title="لوحة الربحية" breadcrumb={["الربحية", "اللوحة"]} icon={<TrendingUp className="size-5" />}
        subtitle={o ? `${periodText(o.from, o.to)} · ضمن نطاق صلاحياتك` : "…"} actions={<PeriodPicker period={period} />} />

      {overview.isPending || !o || !s ? (
        <div className="space-y-4"><Skeleton className="h-28 !rounded-xl" /><Skeleton className="h-80 !rounded-xl" /></div>
      ) : (
        <>
          {/* ===== 1) الحقيقة الصافية ===== */}
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <StatCard className="stagger" style={stagger(0)} label="صافي الربح الحقيقي" value={amount(s.netProfit)} tone={s.netProfit < 0 ? "danger" : "success"} icon={<TrendingUp className="size-5" />}
              hint={delta !== null ? `هامش ${pct(s.netMargin)} · ${delta >= 0 ? "▲" : "▼"} ${pct(Math.abs(delta))} عن الفترة السابقة` : `هامش صافٍ ${pct(s.netMargin)}`} />
            <StatCard className="stagger" style={stagger(1)} label="صافي المبيعات" value={amount(s.netSales)} tone="primary" icon={<Coins className="size-5" />}
              hint={`${o.invoices} عملية · ${o.customers} عميل · مجمل ${pct(s.grossMargin)}`} />
            <StatCard className="stagger" style={stagger(2)} label="التكاليف الخفية" value={amount(s.costToServe)} tone="warning" icon={<Wallet className="size-5" />}
              hint={`تأكل ${pct(s.grossProfit ? (s.costToServe / s.grossProfit) * 100 : 0)} من مجمل الربح · التفصيل`} onClick={() => setCostsOpen(true)} />
            <StatCard className="stagger" style={stagger(3)} label="عمليات خاسرة" value={o.lossInvoices} tone="danger" icon={<ReceiptText className="size-5" />}
              hint={`من ${o.invoices} · ${o.openAlerts} إنذار مفتوح`} onClick={() => go("profit.operations", "ربحية العمليات", { lossOnly: "true" })} />
          </div>
          {o.estimatedShare > 0 && (
            <p className="-mt-2 text-xs text-muted">{pct(o.estimatedShare)} من التكاليف التشغيلية تقديرية (رحلات لم تُقفل بعد)، والباقي فعلي من الرحلات المقفلة.</p>
          )}

          {/* ===== 2) ما يحتاج انتباهك ===== */}
          <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1.35fr_1fr]">
            <TrapCard rows={centers.data?.rows} loading={centers.isPending} onOpen={() => go("profit.centers", "مراكز الربحية")} />
            <EarlyWarningCard centers={forecast.data?.centers} horizon={forecast.data?.horizonDays ?? 30} loading={forecast.isPending}
              onOpen={() => go("profit.forecast", "التنبؤ والتوصيات")} onChannels={() => go("profit.forecast", "التنبؤ والتوصيات", { tab: "channels" })} />
          </div>

          {/* ===== 3) من أين يأتي الربح وأين يذهب ===== */}
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
            <Card className="lg:col-span-2">
              <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
                <div>
                  <h3 className="font-bold">سلسلة صافي الربح</h3>
                  <p className="text-xs text-muted">
                    كيف تأكل التكاليف الخفية مجمل الربح: صافي المبيعات {compact(s.netSales)} ناقص البضاعة {compact(Math.abs(s.cogs))} = مجمل {compact(s.grossProfit)}
                  </p>
                </div>
                <button type="button" onClick={() => setCostsOpen(true)} className="text-xs font-semibold text-primary hover:underline">تفصيل التكاليف</button>
              </div>
              <WaterfallChart steps={profitChain(s)} format={compact} base={s.netSales} height={260} totalColor="var(--sr-section-profit)" />
            </Card>
            <CostGroupsCard s={s} onDetails={() => setCostsOpen(true)} />
          </div>

          <Card>
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <h3 className="font-bold">صافي الربح اليومي</h3>
              <span className="text-xs text-muted">الأحمر أيام خاسرة بعد تحميل تكاليفها</span>
            </div>
            <SignedBarChart format={amount} height={180}
              data={o.trend.map((d) => ({ label: fmtDate(d.date, { day: "numeric", month: "short" }), value: d.netProfit, detail: `صافي المبيعات ${amount(d.netSales)} · مجمل ${amount(d.grossProfit)}` }))} />
          </Card>

          <DrillLinks onOpen={(dimension) => go("profit.analysis", "تحليل الربحية", { dimension })} />

          <CostsDrawer open={costsOpen} onClose={() => setCostsOpen(false)} s={s} />
        </>
      )}
    </section>
  );
}

const groupColors: Record<string, string> = { field: "var(--sr-info)", channel: "#a855f7", credit: "var(--sr-warning)", structure: "var(--sr-primary)" };

/** أين تذهب التكاليف: المجموعات الأربع مرتبة بحجمها ونسبتها من صافي المبيعات. */
function CostGroupsCard({ s, onDetails }: { s: Statement; onDetails: () => void }) {
  const groups = costGroups(s).sort((a, b) => a.value - b.value);
  const max = Math.max(...groups.map((g) => Math.abs(g.value)), 1);
  return (
    <Card>
      <div className="mb-4 flex items-start justify-between gap-2">
        <div>
          <h3 className="font-bold">أين تذهب التكاليف</h3>
          <p className="text-xs text-muted">من صافي المبيعات</p>
        </div>
        <button type="button" onClick={onDetails} className="text-xs font-semibold text-primary hover:underline">التفصيل</button>
      </div>
      <ul className="space-y-3.5">
        {groups.map((g) => (
          <li key={g.key}>
            <div className="mb-1 flex items-baseline justify-between gap-2 text-sm">
              <span className="truncate">{g.name}</span>
              <span className="flex shrink-0 items-baseline gap-1.5 tabular-nums"><b>{compact(Math.abs(g.value))}</b><span className="text-xs text-muted">{pct(s.netSales ? (Math.abs(g.value) / s.netSales) * 100 : 0)}</span></span>
            </div>
            <div className="h-2 overflow-hidden rounded-full bg-surface-alt">
              <div className="h-full rounded-full" style={{ width: `${(Math.abs(g.value) / max) * 100}%`, background: groupColors[g.key] }} />
            </div>
          </li>
        ))}
      </ul>
      <p className="mt-4 border-t border-line pt-3 text-xs text-muted">
        المجموع <b className="tabular-nums text-fg">{amount(s.costToServe)}</b> · {pct(s.netSales ? (s.costToServe / s.netSales) * 100 : 0)} من المبيعات
      </p>
    </Card>
  );
}

/** تفصيل التكاليف عند الطلب: كل مجموعة بمكوناتها، مقابل صافي المبيعات. */
function CostsDrawer({ open, onClose, s }: { open: boolean; onClose: () => void; s: Statement }) {
  const share = (v: number) => pct(s.netSales ? (Math.abs(v) / s.netSales) * 100 : 0);
  return (
    <Drawer open={open} onClose={onClose} title="تفصيل التكاليف التشغيلية" subtitle={`${amount(s.costToServe)} ر.ي · ${share(s.costToServe)} من صافي المبيعات`}>
      <div className="space-y-6">
        {costGroups(s).map((g: CostGroup) => (
          <section key={g.key}>
            <h3 className="mb-2 flex items-center gap-2 text-sm font-bold"><span className="size-2.5 rounded-full" style={{ background: groupColors[g.key] }} />{g.name}</h3>
            <SummaryList rows={[
              ...g.parts.map((x) => ({ label: x.name, value: <span>{amount(Math.abs(x.value))} <span className="text-xs text-faint">{share(x.value)}</span></span> })),
              { label: "المجموع", value: amount(Math.abs(g.value)), total: true },
            ]} />
          </section>
        ))}
        <SummaryList rows={[
          { label: "مجمل الربح", value: amount(s.grossProfit) },
          { label: "ناقص التكاليف التشغيلية", value: `\u200E−${amount(s.costToServe)}`, tone: "danger" },
          { label: "صافي الربح الحقيقي", value: amount(s.netProfit), total: true, tone: s.netProfit < 0 ? "danger" : "success" },
        ]} className="rounded-lg bg-surface-alt p-3" />
      </div>
    </Drawer>
  );
}

const drill: { dimension: Dimension; label: string }[] = [
  { dimension: "Team", label: "الفرق" }, { dimension: "Territory", label: "المناطق" }, { dimension: "Rep", label: "المناديب" },
  { dimension: "Customer", label: "العملاء" }, { dimension: "Product", label: "الأصناف" }, { dimension: "Category", label: "الفئات" },
];

/** الانتقال إلى التحليل بالبعد المطلوب بدل تكرار جداوله في اللوحة. */
function DrillLinks({ onOpen }: { onOpen: (dimension: Dimension, label: string) => void }) {
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-xl bg-surface px-4 py-3 shadow-card ring-1 ring-line">
      <span className="flex items-center gap-1.5 text-sm font-semibold text-muted"><ListTree className="size-4" />حلّل الربحية حسب</span>
      {drill.map((d) => (
        <button key={d.dimension} type="button" onClick={() => onOpen(d.dimension, d.label)}
          className="rounded-full bg-surface-alt px-3 py-1 text-sm font-medium text-fg ring-1 ring-line transition hover:bg-primary-soft hover:text-primary">{d.label}</button>
      ))}
    </div>
  );
}

/**
 * فخ المبيعات الخادعة: مراكز الربحية (مناديب وموزعون ووكلاء) مرتبة بحجم المبيعات، وبجانب كل منها صافي ربحه الحقيقي
 * وترتيبه فيه. من يتصدر المبيعات وهو خاسر أو متأخر كثيراً في الربح يُبرز — هذه هي الحقيقة التي تخفيها تقارير المبيعات.
 */
function TrapCard({ rows, loading, onOpen }: { rows?: RankRow[]; loading: boolean; onOpen: () => void }) {
  const bySales = [...(rows ?? [])].sort((a, b) => a.salesRank - b.salesRank).slice(0, 5);
  const max = Math.max(...bySales.map((r) => Math.max(r.statement.netSales, Math.abs(r.statement.netProfit))), 1);
  const traps = bySales.filter((r) => r.salesRank <= 3 && (r.statement.netProfit < 0 || r.profitRank - r.salesRank >= 3));
  return (
    <Card padded={false}>
      <div className="flex items-start justify-between gap-3 border-b border-line px-5 py-3.5">
        <div>
          <h3 className="flex items-center gap-2 text-base font-semibold"><Scale className="size-4 text-primary" />فخ المبيعات الخادعة</h3>
          <p className="mt-0.5 text-xs text-muted">الأعلى مبيعاً ليس بالضرورة الأعلى ربحاً: المراكز بحجم مبيعاتها وصافي ربحها بعد كل التكاليف الخفية.</p>
        </div>
        <button onClick={onOpen} className="flex shrink-0 items-center gap-1 text-xs font-semibold text-primary hover:underline">كل المراكز<ArrowLeft className="size-3.5" /></button>
      </div>
      {traps.length > 0 && (
        <div className="space-y-1.5 border-b border-line bg-danger-soft/60 px-5 py-3 text-sm">
          {traps.map((t) => (
            <p key={(t.id ?? "") + t.name} className="flex items-start gap-2 text-danger">
              <TrendingDown className="mt-0.5 size-4 shrink-0" />
              <span><b>{t.name}</b> الـ{t.salesRank} في المبيعات ({compact(t.statement.netSales)})
                {t.statement.netProfit < 0 ? <> لكنه <b>خاسر فعلياً: {amount(t.statement.netProfit)}</b></> : <> لكنه الـ{t.profitRank} في صافي الربح</>}</span>
            </p>
          ))}
        </div>
      )}
      {loading ? <div className="space-y-2 p-5">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-10" />)}</div> : (
        <ul className="divide-y divide-line">
          {bySales.map((r) => {
            const lossy = r.statement.netProfit < 0;
            return (
              <li key={(r.id ?? "") + r.name} className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-3 gap-y-1.5 px-5 py-2.5">
                <span className="flex min-w-0 items-center gap-2 text-sm">
                  <b className="truncate">{r.name}</b>{r.kind && <Badge tone={channelInfo[r.kind].tone}>{channelInfo[r.kind].label}</Badge>}
                </span>
                <RankShift sales={r.salesRank} profit={r.profitRank} />
                <span className="col-span-2 grid grid-cols-2 gap-3 text-[11px] text-muted">
                  <span>
                    <span className="flex justify-between"><span>المبيعات</span><b className="tabular-nums text-fg">{compact(r.statement.netSales)}</b></span>
                    <span className="mt-0.5 block h-1.5 overflow-hidden rounded-full bg-surface-alt"><span className="block h-full rounded-full bg-primary/70" style={{ width: `${(r.statement.netSales / max) * 100}%` }} /></span>
                  </span>
                  <span>
                    <span className="flex justify-between"><span>صافي الربح</span><b className={`tabular-nums ${lossy ? "text-danger" : "text-success"}`}>{compact(r.statement.netProfit)} · {pct(r.statement.netMargin)}</b></span>
                    <span className="mt-0.5 block h-1.5 overflow-hidden rounded-full bg-surface-alt"><span className={`block h-full rounded-full ${lossy ? "bg-danger" : "bg-success"}`} style={{ width: `${Math.max(2, (Math.abs(r.statement.netProfit) / max) * 100)}%` }} /></span>
                  </span>
                </span>
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}

/** الإنذار المبكر: من سيتحول إلى خسارة وبعد كم يوماً، والأنماط الخفية — قبل أن تظهر في أي إقفال مالي. */
function EarlyWarningCard({ centers, horizon, loading, onOpen, onChannels }: {
  centers?: ForecastView[]; horizon: number; loading: boolean; onOpen: () => void; onChannels: () => void;
}) {
  const risky = (centers ?? [])
    .filter((c) => c.status === "AtRisk" || c.status === "Declining" || c.pattern)
    .sort((a, b) => (a.daysToLoss ?? 999) - (b.daysToLoss ?? 999));
  return (
    <Card padded={false}>
      <div className="flex items-start justify-between gap-3 border-b border-line px-5 py-3.5">
        <div>
          <h3 className="flex items-center gap-2 text-base font-semibold"><Hourglass className="size-4 text-warning" />الإنذار المبكر</h3>
          <p className="mt-0.5 text-xs text-muted">من يتجه للخسارة خلال {horizon} يوماً إن استمر على نمطه، قبل أي إقفال مالي.</p>
        </div>
        <button onClick={onOpen} className="flex shrink-0 items-center gap-1 text-xs font-semibold text-primary hover:underline">التنبؤ والتوصيات<ArrowLeft className="size-3.5" /></button>
      </div>
      {loading ? <div className="space-y-2 p-5">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-12" />)}</div>
        : risky.length === 0 ? <p className="px-5 py-10 text-center text-sm text-faint">لا مراكز تتجه للخسارة على اتجاه الفترة.</p>
        : (
          <ul className="divide-y divide-line">
            {risky.slice(0, 4).map((c) => (
              <li key={c.id} className="space-y-1 px-5 py-3">
                <p className="flex flex-wrap items-center gap-2 text-sm">
                  <b>{c.centerName}</b><Badge tone={channelInfo[c.centerKind].tone}>{channelInfo[c.centerKind].label}</Badge>
                  <span className={`ms-auto rounded-full px-2 py-0.5 text-xs font-semibold ${c.status === "AtRisk" ? "bg-danger-soft text-danger" : "bg-warning-soft text-warning"}`}>
                    {c.daysToLoss === 0 ? "خاسر الآن" : c.daysToLoss !== null && c.status === "AtRisk" ? `خسارة خلال ${c.daysToLoss} يوماً` : c.status === "Declining" ? "يتراجع" : "نمط خفي"}
                  </span>
                </p>
                {c.pattern && <p className="flex items-start gap-1.5 text-xs text-warning"><Eye className="mt-0.5 size-3.5 shrink-0" />{c.pattern}</p>}
                {!c.pattern && c.causes[0] && <p className="line-clamp-2 text-xs text-muted">{c.causes[0]}</p>}
              </li>
            ))}
          </ul>
        )}
      <div className="border-t border-line px-5 py-2.5">
        <button onClick={onChannels} className="flex items-center gap-1.5 text-xs font-semibold text-primary hover:underline"><Scale className="size-3.5" />الشريك أم المناديب؟ مفاضلة القنوات بالأرقام</button>
      </div>
    </Card>
  );
}

export function RankShift({ sales, profit }: { sales: number; profit: number }) {
  const gap = profit - sales;
  return (
    <span className="inline-flex items-center gap-1 text-xs tabular-nums" title={`الترتيب في المبيعات ${sales}، وفي صافي الربح ${profit}`}>
      <span className="rounded bg-surface-alt px-1.5 py-0.5">{sales}</span>←
      <span className={`rounded px-1.5 py-0.5 font-bold ${gap > 0 ? "bg-danger-soft text-danger" : gap < 0 ? "bg-success-soft text-success" : "bg-surface-alt"}`}>{profit}</span>
    </span>
  );
}
