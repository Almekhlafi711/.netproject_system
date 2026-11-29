import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, Crown, Handshake, ReceiptText, Scale, TrendingDown, TrendingUp, Trophy, UserRound } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { Badge } from "../../components/ui/fields";
import { Drawer } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { amount, channelInfo, compact, filterOf, pct, profitApi, type Channel, type RankRow, type Statement } from "./profit-api";
import { MarginPill, OperatingCostBars, PeriodPicker, periodText, StatementTable, usePeriod } from "./profit-common";
import { RankShift } from "./profit-dashboard";

// ============================================================================
// مراكز الربحية (FR-26 / FR-27 / UC-33): المناديب والموزعون والوكلاء في ترتيب واحد بصافي الربح بجوار حجم المبيعات،
// وتمييز الأعلى مبيعاً والخاسر فعلياً؛ ومقارنة القنوات الثلاث بسلسلة ربحها (أساس مفاضلة القنوات FR-32).
// كل رقم من دفتر الربحية نفسه، فمجموع المراكز يطابق إجمالي الشركة.
// ============================================================================

const channelColor: Record<Channel, string> = { Direct: "var(--sr-primary)", Distributor: "var(--sr-section-dist)", Agent: "#d97706" };

export function ProfitCentersScreen() {
  const period = usePeriod(30);
  const f = { from: period.from, to: period.to };
  const centers = useQuery({ queryKey: ["profit", "ranking", "Center", f], queryFn: () => profitApi.ranking("Center", f), placeholderData: (p) => p });
  const channels = useQuery({ queryKey: ["profit", "ranking", "Channel", f], queryFn: () => profitApi.ranking("Channel", f), placeholderData: (p) => p });
  const [selected, setSelected] = useState<RankRow | null>(null);
  const [kind, setKind] = useState<Channel | "">("");
  const c = centers.data;
  const rows = useMemo(() => (c?.rows ?? []).filter((r) => !kind || r.kind === kind), [c, kind]);
  const maxSales = Math.max(...(c?.rows ?? []).map((r) => r.statement.netSales), 1);
  const maxProfit = Math.max(...(c?.rows ?? []).map((r) => Math.abs(r.statement.netProfit)), 1);
  const reconciles = c ? Math.abs(c.rows.reduce((s, x) => s + x.statement.netProfit, 0) - c.total.netProfit) < 1 : false;
  // الفخ: من هم في أعلى المبيعات وصافي ربحهم سالب أو ترتيبهم في الربح أسوأ كثيراً
  const traps = (c?.rows ?? []).filter((r) => r.salesRank <= 3 && (r.statement.netProfit < 0 || r.profitRank - r.salesRank >= 3));

  return (
    <section className="space-y-5">
      <PageHeader title="مراكز الربحية" breadcrumb={["الربحية", "مراكز الربحية"]} icon={<Trophy className="size-5" />}
        subtitle={c ? `${periodText(c.from, c.to)} · ${c.rows.length} مركز: مناديب وموزعون ووكلاء بترتيب واحد` : "…"}
        actions={<PeriodPicker period={period} />} />

      {traps.length > 0 && (
        <div className="space-y-2">
          {traps.map((t) => (
            <div key={(t.id ?? "") + t.name} className="flex flex-wrap items-center gap-3 rounded-xl bg-danger-soft p-4 text-sm">
              <TrendingDown className="size-5 text-danger" />
              <p className="min-w-0 flex-1">
                <b>{t.name}</b> {t.kind && <Badge tone={channelInfo[t.kind].tone}>{channelInfo[t.kind].label}</Badge>} الـ{t.salesRank} في المبيعات ({amount(t.statement.netSales)})
                {t.statement.netProfit < 0 ? <> لكنه <b className="text-danger">خاسر فعلياً: صافي {amount(t.statement.netProfit)}</b></> : <> لكنه الـ{t.profitRank} في صافي الربح</>} — الأعلى مبيعاً ليس الأعلى ربحاً.
              </p>
              <Button size="sm" onClick={() => setSelected(t)}>لماذا؟</Button>
            </div>
          ))}
        </div>
      )}

      <div className="grid grid-cols-1 gap-3 lg:grid-cols-3">
        {channels.isPending && [0, 1, 2].map((x) => <Skeleton key={x} className="h-64 !rounded-2xl" />)}
        {(channels.data?.rows ?? []).map((ch, idx) => <ChannelCard key={ch.name} row={ch} index={idx} total={channels.data!.total} />)}
      </div>

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1.5fr_1fr]">
        <Card padded={false}>
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line p-3">
            <div className="flex rounded-lg bg-surface-alt p-0.5">
              {([["", "الكل"], ["Direct", "المناديب"], ["Distributor", "الموزعون"], ["Agent", "الوكلاء"]] as [Channel | "", string][]).map(([k, label]) => (
                <button key={label} onClick={() => setKind(k)} className={`rounded-md px-3 py-1.5 text-sm font-medium ${kind === k ? "bg-surface shadow-sm" : "text-muted hover:text-fg"}`}>{label}</button>
              ))}
            </div>
            {c && (
              <span className={`flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs ${reconciles ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
                <Scale className="size-3.5" />{reconciles ? "مجموع المراكز يطابق إجمالي الشركة" : "لا يطابق الإجمالي"}
              </span>
            )}
          </div>
          {centers.isPending ? <div className="space-y-2 p-4">{[0, 1, 2, 3, 4].map((x) => <Skeleton key={x} className="h-14" />)}</div> : (
            <ol className="divide-y divide-line">
              {rows.map((r, idx) => (
                <li key={(r.id ?? "") + r.name} className="stagger" style={stagger(Math.min(idx, 12))}>
                  <button onClick={() => setSelected(r)} className="grid w-full grid-cols-[2.25rem_minmax(0,1fr)_auto] items-center gap-3 px-4 py-3 text-start hover:bg-surface-alt/60">
                    <span className={`grid size-8 place-items-center rounded-full text-sm font-black ${r.profitRank === 1 ? "bg-warning-soft text-warning" : "bg-surface-alt text-muted"}`}>
                      {r.profitRank === 1 ? <Crown className="size-4" /> : r.profitRank}
                    </span>
                    <span className="min-w-0">
                      <span className="flex items-center gap-2"><b className="truncate">{r.name}</b>{r.kind && <Badge tone={channelInfo[r.kind].tone}>{channelInfo[r.kind].label}</Badge>}</span>
                      <span className="mt-1.5 block space-y-1">
                        <Bar value={r.statement.netSales} max={maxSales} color="bg-slate-400/60" label={`مبيعات ${compact(r.statement.netSales)}`} />
                        <Bar value={r.statement.netProfit} max={maxProfit} color={r.statement.netProfit < 0 ? "bg-danger" : "bg-success"} label={`صافي ${compact(r.statement.netProfit)}`} />
                      </span>
                    </span>
                    <span className="flex flex-col items-end gap-1">
                      <MarginPill value={r.statement.netMargin} />
                      <RankShift sales={r.salesRank} profit={r.profitRank} />
                    </span>
                  </button>
                </li>
              ))}
            </ol>
          )}
        </Card>

        <Card>
          <h3 className="mb-1 font-bold">مصفوفة المبيعات × الهامش</h3>
          <p className="mb-3 text-xs text-muted">كل نقطة مركز ربحية: يميناً الأعلى مبيعاً، وأعلى الأفضل هامشاً. ما تحت الخط الصفري يخسر.</p>
          {c ? <Scatter rows={c.rows} onPick={setSelected} /> : <Skeleton className="h-72" />}
          <div className="mt-3 flex flex-wrap gap-3 text-xs">
            {(Object.keys(channelColor) as Channel[]).map((k) => <span key={k} className="flex items-center gap-1.5"><span className="size-2.5 rounded-full" style={{ background: channelColor[k] }} />{channelInfo[k].plural}</span>)}
          </div>
        </Card>
      </div>

      {selected && <CenterDrawer row={selected} from={period.from} to={period.to} onClose={() => setSelected(null)} />}
    </section>
  );
}

function Bar({ value, max, color, label }: { value: number; max: number; color: string; label: string }) {
  return (
    <span className="flex items-center gap-2">
      <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt"><span className={`block h-full rounded-full ${color}`} style={{ width: `${Math.max(2, Math.abs(value) / max * 100)}%` }} /></span>
      <span className="w-24 shrink-0 text-[11px] tabular-nums text-muted">{label}</span>
    </span>
  );
}

/** بطاقة قناة: سلسلة ربحها مختصرة وحصتها من مبيعات الشركة وربحها. */
function ChannelCard({ row, index, total }: { row: RankRow; index: number; total: Statement }) {
  const s = row.statement;
  const k = row.kind ?? "Direct";
  const base = s.netSales || 1;
  const lines = [
    { label: "الخصم التجاري", value: -s.tradeDiscount },
    { label: "تكاليف الميدان والوقت", value: -(s.fuel + s.depreciation + s.timeCost + s.fieldEstimate) },
    { label: "الحوافز", value: -s.incentive },
    { label: "النقل", value: -s.transport },
    { label: "الترويج", value: -s.promotion },
    { label: "الائتمان", value: -s.creditCost },
    { label: "الثابتة والهيكلية والعمولة", value: -(s.fixedCost + s.structural + s.commission) },
  ].filter((x) => Math.round(x.value) !== 0);
  return (
    <Card className="stagger" style={stagger(index)}>
      <div className="flex items-center justify-between gap-2">
        <h3 className="flex items-center gap-2 font-bold">{k === "Direct" ? <UserRound className="size-4" /> : <Handshake className="size-4" />}{row.name}</h3>
        <MarginPill value={s.netMargin} />
      </div>
      <div className="mt-3 grid grid-cols-2 gap-2">
        <span className="rounded-lg bg-surface-alt p-2 text-xs">صافي المبيعات<b className="block text-base tabular-nums">{compact(s.netSales)}</b><span className="text-faint">{pct(total.netSales ? (s.netSales / total.netSales) * 100 : 0)} من الشركة</span></span>
        <span className={`rounded-lg p-2 text-xs ${s.netProfit < 0 ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>صافي الربح<b className="block text-base tabular-nums">{compact(s.netProfit)}</b><span className="opacity-80">مجمل {pct(s.grossMargin)}</span></span>
      </div>
      <ul className="mt-3 space-y-1.5 text-xs">
        {lines.map((x) => (
          <li key={x.label} className="flex items-center gap-2">
            <span className="w-36 shrink-0 text-muted">{x.label}</span>
            <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt"><span className="block h-full rounded-full" style={{ width: `${Math.min(100, (x.value / base) * 100 * 6)}%`, background: channelColor[k] }} /></span>
            <span className="w-12 shrink-0 text-end tabular-nums">{pct((x.value / base) * 100)}</span>
          </li>
        ))}
      </ul>
    </Card>
  );
}

/** مخطط انتشار: المبيعات (أفقياً) مقابل هامش صافي الربح (رأسياً). */
function Scatter({ rows, onPick }: { rows: RankRow[]; onPick: (r: RankRow) => void }) {
  const [hover, setHover] = useState<RankRow | null>(null);
  const w = 360, h = 280, pad = 28;
  const maxSales = Math.max(...rows.map((r) => r.statement.netSales), 1);
  const margins = rows.map((r) => r.statement.netMargin);
  const top = Math.max(...margins, 2) + 2, bottom = Math.min(...margins, -2) - 2;
  // الأعلى مبيعاً يميناً (كما يقول وصف المخطط)
  const x = (v: number) => pad + (v / maxSales) * (w - 2 * pad);
  const y = (m: number) => pad + ((top - m) / (top - bottom)) * (h - 2 * pad);
  return (
    <div className="relative">
      <svg viewBox={`0 0 ${w} ${h}`} className="w-full" role="img" aria-label="المبيعات مقابل الهامش">
        <line x1={pad} x2={w - pad} y1={y(0)} y2={y(0)} stroke="currentColor" className="text-danger/40" strokeDasharray="4 4" />
        <text x={w - pad} y={y(0) - 4} textAnchor="end" className="fill-current text-[9px] text-danger">هامش 0%</text>
        <text x={w - pad} y={h - 6} textAnchor="end" className="fill-current text-[9px] text-faint">مبيعات أعلى →</text>
        {rows.map((r) => {
          const k = r.kind ?? "Direct";
          return (
            <circle key={(r.id ?? "") + r.name} cx={x(r.statement.netSales)} cy={y(r.statement.netMargin)} r={hover === r ? 9 : 7}
              fill={channelColor[k]} fillOpacity={0.85} stroke="white" strokeWidth={1.5} className="cursor-pointer transition-all"
              onMouseEnter={() => setHover(r)} onMouseLeave={() => setHover(null)} onClick={() => onPick(r)} />
          );
        })}
      </svg>
      {hover && (
        <div className="pointer-events-none absolute start-2 top-2 rounded-lg bg-surface p-2 text-xs shadow-pop ring-1 ring-line">
          <b>{hover.name}</b><span className="block tabular-nums text-muted">مبيعات {amount(hover.statement.netSales)} · هامش {pct(hover.statement.netMargin)}</span>
        </div>
      )}
    </div>
  );
}

function CenterDrawer({ row, from, to, onClose }: { row: RankRow; from: string; to: string; onClose: () => void }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const own = filterOf("Center", row);
  const isPartner = !!row.kind && row.kind !== "Direct";
  const s = row.statement;
  const products = useQuery({
    queryKey: ["profit", "ranking", "Category", { from, to, ...own }],
    queryFn: () => profitApi.ranking("Category", { from, to, ...own }),
  });
  return (
    <Drawer open onClose={onClose} title={row.name}
      subtitle={<span className="flex flex-wrap items-center gap-2">{row.kind && <Badge tone={channelInfo[row.kind].tone}>{channelInfo[row.kind].label}</Badge>}صافي الربح <b className={s.netProfit < 0 ? "text-danger" : ""}>{amount(s.netProfit)}</b><MarginPill value={s.netMargin} /><RankShift sales={row.salesRank} profit={row.profitRank} /></span>}
      footer={<>
        <Button icon={<ReceiptText className="size-4" />} onClick={() => open({ key: `profit.operations:${row.id}`, screen: "profit.operations", title: `عمليات ${row.name}`, params: own as Record<string, string> })}>عملياته</Button>
        {isPartner && row.id && can(user, Permissions.distribution.read) && (
          <Button icon={<ArrowLeft className="size-4" />} onClick={() => open({ key: `dist.account:${row.id}`, screen: "dist.account", title: `حساب ${row.name}`, params: { partnerId: row.id! } })}>كشف الحساب</Button>
        )}
        {!isPartner && row.id && (
          <Button icon={<TrendingUp className="size-4" />} onClick={() => open({ key: `team.rep:${row.id}`, screen: "team.rep", title: row.name, params: { repId: row.id!, name: row.name } })}>ملف المندوب</Button>
        )}
      </>}>
      <div className="space-y-5">
        <Card padded={false} className="p-3"><StatementTable s={s} /></Card>
        <div><h4 className="mb-2 font-bold">تكلفة الخدمة</h4><OperatingCostBars s={s} /></div>
        <div>
          <h4 className="mb-2 font-bold">الربحية حسب الفئة</h4>
          {products.isPending ? <Skeleton className="h-24" /> : (
            <ul className="space-y-1.5">
              {(products.data?.rows ?? []).map((x) => (
                <li key={x.name} className="flex items-center justify-between gap-2 rounded-lg bg-surface-alt px-3 py-2 text-sm">
                  <span className="min-w-0 truncate">{x.name}</span>
                  <span className="flex shrink-0 items-center gap-2 tabular-nums"><span className="text-xs text-muted">{compact(x.statement.netSales)}</span><b className={x.statement.netProfit < 0 ? "text-danger" : ""}>{compact(x.statement.netProfit)}</b><MarginPill value={x.statement.netMargin} /></span>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </Drawer>
  );
}
