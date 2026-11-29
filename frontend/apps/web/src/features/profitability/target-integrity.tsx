import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, ArrowLeft, Coins, Crosshair, Handshake, NotebookPen, Percent, ScanSearch, ShieldCheck, Users } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtMonth } from "../../lib/format";
import { useWorkspace } from "../../workspace/workspace";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge } from "../../components/ui/fields";
import { Drawer, Tabs } from "../../components/ui/overlay";
import { Segmented } from "../../components/ui/segmented";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton } from "../../components/ui/motion";
import { NoteComposer } from "../notes/notes-screens";
import { amount, channelInfo, forecastApi, mixVerdictInfo, pct, profitApi, verdictInfo, type IntegrityRow, type PartnerMixRow, type TargetAssessment } from "./profit-api";
import { PeriodPicker, periodText, usePeriod } from "./profit-common";

// ============================================================================
// كشف تحايل الأهداف (FR-28 / UC-27): هل بلغ المندوب هدفه النقدي بمزيج المنتجات المستهدف، أم بالأصناف السهلة
// منخفضة الهامش أو بالخصومات؟ لكل مندوب: الإنجاز النقدي مقابل إنجاز المزيج، وجسر الهامش من هامش مزيج الهدف إلى
// المحقق مفصّلاً بالريال، والحكم بأسبابه، وكتابة ملاحظة أداء مبنية عليه بنقرة.
// ============================================================================

type Side = "reps" | "partners";

/** كشف حقيقة الأرقام بوجهيها: المناديب (تحايل الأهداف) والموزعون والوكلاء (حقيقة الهوامش). */
export function TargetIntegrityScreen({ params }: { params?: Record<string, string> }) {
  const [side, setSide] = useState<Side>(params?.tab === "partners" ? "partners" : "reps");
  const tabs = (
    <Tabs active={side} onChange={setSide} tabs={[
      { key: "reps", label: "المناديب: تحايل الأهداف", icon: <Users className="size-4" /> },
      { key: "partners", label: "الموزعون والوكلاء: حقيقة الهوامش", icon: <Handshake className="size-4" /> },
    ]} />
  );
  return side === "reps" ? <RepsIntegrity params={params} tabs={tabs} /> : <PartnerMixView tabs={tabs} />;
}

function RepsIntegrity({ params, tabs }: { params?: Record<string, string>; tabs: React.ReactNode }) {
  const { user } = useAuth();
  const [month, setMonth] = useState<string | undefined>(params?.month);
  const [selected, setSelected] = useState<IntegrityRow | null>(null);
  const [noteFor, setNoteFor] = useState<IntegrityRow | null>(null);
  const report = useQuery({ queryKey: ["profit", "integrity", month ?? "default"], queryFn: () => profitApi.integrity(month), placeholderData: (p) => p });
  const r = report.data;
  const canWrite = can(user, Permissions.notifications.notesWrite);
  // المجاميع من صفوف الجدول نفسه (موجبها = خسارة)، فتطابق المؤشرات ما يراه المستخدم أسفلها دائماً
  const totals = (r?.rows ?? []).reduce((t, x) => ({
    mix: t.mix + Math.max(0, x.assessment.mixLoss + x.assessment.itemLoss),
    price: t.price + Math.max(0, x.assessment.priceLoss),
    watch: t.watch + (x.assessment.verdict === "Watch" ? 1 : 0),
  }), { mix: 0, price: 0, watch: 0 });

  return (
    <section className="space-y-5">
      <PageHeader title="كشف تحايل الأهداف" breadcrumb={["الربحية", "كشف الأهداف"]} icon={<ScanSearch className="size-5" />}
        subtitle={r ? `${fmtMonth(r.month)}${r.isCurrent ? ` · مضى ${r.elapsed}% من الشهر (المقارنة بوتيرة الهدف حتى اليوم)` : " · شهر مكتمل"}` : "…"}
        actions={r && <Segmented aria-label="الشهر" value={r.month} onChange={setMonth} options={r.months.map((m) => ({ value: m, label: fmtMonth(m) }))} />} />

      {tabs}

      <HowItWorks>
        <b>إنجاز المزيج</b> = ما بلغه المندوب من هدف كل فئة بحد أقصى هدفها؛ البيع الزائد في فئة لا يعوّض نقص أخرى.
        من بلغ هدفه النقدي بالأصناف السهلة يظهر إنجازه النقدي عالياً وإنجاز مزيجه منخفضاً، ويُقاس أثر ذلك على مجمل الربح بهوامش الشركة للفترة نفسها.
      </HowItWorks>

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard label="بلغوا الهدف بطريقة مكلفة" value={r?.flagged ?? 0} tone={r?.flagged ? "danger" : "success"} icon={<AlertTriangle className="size-5" />}
          hint={totals.watch ? `و${totals.watch} للمتابعة` : "أصناف منخفضة الهامش أو خصومات مرتفعة"} />
        <StatCard label="كلفة المزيج والأصناف" value={amount(totals.mix)} tone={totals.mix > 0 ? "warning" : "success"} icon={<Coins className="size-5" />} hint="على مجمل الربح لدى كل المناديب" />
        <StatCard label="كلفة السعر والخصم" value={amount(totals.price)} tone={totals.price > 0 ? "warning" : "success"} icon={<Percent className="size-5" />} hint="فرق الأسعار عن المعتاد" />
        <StatCard label="هامش الشركة المرجعي" value={pct(r?.benchmarkMargin)} tone="info" icon={<ShieldCheck className="size-5" />} hint={r ? `متوسط الخصم ${pct(r.benchmarkDiscount)}` : undefined} />
      </div>

      {r && r.margins.length > 0 && <MarginChips title={`هوامش الفئات في الشركة (${fmtMonth(r.month)})`} items={r.margins.map((m) => ({ category: m.category, margin: m.margin, good: m.margin >= r.benchmarkMargin }))} />}

      {report.isPending ? <Skeleton className="h-64 !rounded-xl" />
        : !r || r.rows.length === 0 ? <Card><EmptyState icon={<Crosshair className="size-6" />} title="لا أهداف لهذا الشهر" description="يظهر الكشف بعد وضع أهداف المناديب بمزيجها من «التخطيط ← الأهداف»." /></Card>
        : (
          <DataTable columns={repColumns(r.isCurrent, canWrite ? setNoteFor : undefined)} rows={[...r.rows].sort((x, y) => verdictRank(x) - verdictRank(y) || y.assessment.gap - x.assessment.gap)}
            rowKey={(x) => x.targetId} total={r.rows.length} page={1} pageSize={Math.max(r.rows.length, 1)} onPageChange={() => {}}
            onRowOpen={setSelected} exportName="target-integrity" quickSearch={false} />
        )}

      {selected && r && <RepDrawer row={selected} month={r.month} isCurrent={r.isCurrent} onClose={() => setSelected(null)} onNote={canWrite ? () => setNoteFor(selected) : undefined} />}
      {noteFor && r && (
        <NoteComposer open onClose={() => setNoteFor(null)} repId={noteFor.repId} repName={noteFor.repName}
          kind={noteFor.assessment.verdict === "Balanced" ? "Praise" : "Coaching"}
          topic={noteFor.assessment.verdict === "Discounting" ? "Profitability" : noteFor.assessment.verdict === "Balanced" ? "Sales" : "Mix"}
          reference={`كشف الأهداف ${r.month.slice(0, 7)}`} body={noteFor.assessment.reasons.join("\n")} />
      )}
    </section>
  );
}

/** الأخطر أولاً: تحايل ← خصم مرتفع ← للمتابعة ← متأخر ← متوازن. */
const verdictRank = (x: IntegrityRow) => ({ Gaming: 0, Discounting: 1, Watch: 2, Behind: 3, Balanced: 4 } as Record<string, number>)[x.assessment.verdict] ?? 5;

function repColumns(isCurrent: boolean, onNote?: (row: IntegrityRow) => void): Column<IntegrityRow>[] {
  return [
    {
      key: "rep", header: "المندوب", value: (x) => x.repName,
      render: (x) => <span><b className="flex flex-wrap items-center gap-1.5">{x.repName}{!x.approved && <Badge tone="slate">غير معتمد</Badge>}</b><span className="text-xs text-muted">{x.teamName ?? "بلا فريق"}</span></span>,
    },
    { key: "cash", header: isCurrent ? "النقدي (بالوتيرة)" : "الإنجاز النقدي", value: (x) => x.assessment.cashAchievement, render: (x) => <MiniBar value={x.assessment.cashAchievement} color="bg-[var(--sr-section-profit)]" /> },
    {
      key: "mix", header: "إنجاز المزيج", value: (x) => x.assessment.mixAchievement,
      render: (x) => <MiniBar value={x.assessment.mixAchievement} color={x.assessment.gap >= 10 ? "bg-danger" : x.assessment.gap >= 5 ? "bg-warning" : "bg-success"} />,
    },
    {
      key: "margin", header: "الهامش: المستهدف ← المحقق", value: (x) => x.assessment.realizedMargin - x.assessment.expectedMargin, mobile: false,
      render: (x) => {
        const a = x.assessment;
        return <span className="whitespace-nowrap tabular-nums">{pct(a.expectedMargin)} ← <b className={a.realizedMargin < a.expectedMargin ? "text-danger" : "text-success"}>{pct(a.realizedMargin)}</b></span>;
      },
    },
    {
      key: "loss", header: "الكلفة على مجمل الربح", value: (x) => x.assessment.mixLoss + x.assessment.itemLoss + x.assessment.priceLoss,
      render: (x) => {
        const loss = x.assessment.mixLoss + x.assessment.itemLoss + x.assessment.priceLoss;
        return <b className={`tabular-nums ${loss > 0 ? "text-danger" : "text-success"}`}>{loss > 0 ? `\u200E−${amount(loss)}` : `\u200E+${amount(-loss)}`}</b>;
      },
    },
    { key: "verdict", header: "الحكم", value: (x) => verdictInfo[x.assessment.verdict].label, render: (x) => <span title={verdictInfo[x.assessment.verdict].hint}><Badge tone={verdictInfo[x.assessment.verdict].tone}>{verdictInfo[x.assessment.verdict].label}</Badge></span> },
    ...(onNote ? [{
      key: "note", header: "", isAction: true,
      render: (x: IntegrityRow) => <Button size="sm" variant={x.assessment.flagged ? "primary" : "ghost"} icon={<NotebookPen className="size-3.5" />} onClick={() => onNote(x)}>ملاحظة</Button>,
    } satisfies Column<IntegrityRow>] : []),
  ];
}

/** شريط إنجاز صغير للجدول: حتى 150% مع علامة عند 100%. */
function MiniBar({ value, color }: { value: number; color: string }) {
  const scale = 150;
  return (
    <span className="flex w-36 items-center gap-2">
      <span className="relative h-2 flex-1 overflow-hidden rounded-full bg-surface-alt">
        <span className={`block h-full rounded-full ${color}`} style={{ width: `${(Math.min(value, scale) / scale) * 100}%` }} />
        <span className="absolute inset-y-0 w-0.5 bg-fg/40" style={{ insetInlineStart: `${(100 / scale) * 100}%` }} />
      </span>
      <b className="w-12 text-end text-xs tabular-nums">{pct(value)}</b>
    </span>
  );
}

/** «كيف يُحسب؟» مطوي: الشرح متاح لمن يريده ولا يزاحم الأرقام. */
function HowItWorks({ children }: { children: React.ReactNode }) {
  return (
    <details className="group rounded-xl bg-info-soft px-4 py-2.5 text-sm text-info">
      <summary className="cursor-pointer select-none font-semibold">كيف يُحسب؟</summary>
      <p className="mt-2 leading-6">{children}</p>
    </details>
  );
}

/** هوامش الفئات المرجعية في سطر واحد. */
function MarginChips({ title, items }: { title: string; items: { category: string; margin: number; good: boolean; note?: string }[] }) {
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-xl bg-surface px-4 py-3 shadow-card ring-1 ring-line">
      <span className="me-1 text-xs font-semibold text-muted">{title}</span>
      {items.map((m) => (
        <span key={m.category} className={`rounded-md px-2.5 py-1 text-xs ${m.good ? "bg-success-soft text-success" : "bg-warning-soft text-warning"}`}>
          {m.category} <b className="tabular-nums">{pct(m.margin)}</b>{m.note && <span className="opacity-75"> · {m.note}</span>}
        </span>
      ))}
    </div>
  );
}

function AchievementBar({ label, value, color }: { label: string; value: number; color: string }) {
  // المقياس حتى 150% مع علامة عند 100%
  const scale = 150;
  return (
    <div>
      <div className="mb-1 flex justify-between text-xs"><span className="text-muted">{label}</span><b className="tabular-nums">{pct(value)}</b></div>
      <div className="relative h-2.5 overflow-hidden rounded-full bg-surface-alt">
        <div className={`h-full rounded-full ${color}`} style={{ width: `${Math.min(value, scale) / scale * 100}%` }} />
        <span className="absolute inset-y-0 w-0.5 bg-fg/40" style={{ insetInlineStart: `${100 / scale * 100}%` }} title="100%" />
      </div>
    </div>
  );
}

/** جسر الهامش: من هامش مزيج الهدف إلى الهامش المحقق، وكلفة كل خطوة بالريال. */
function MarginBridge({ a }: { a: TargetAssessment }) {
  const steps = [
    { label: "مزيج الهدف", margin: a.expectedMargin, loss: null as number | null },
    { label: "مزيج الفئات", margin: a.mixMargin, loss: a.mixLoss },
    { label: "الأصناف", margin: a.itemMargin, loss: a.itemLoss },
    { label: "المحقق", margin: a.realizedMargin, loss: a.priceLoss },
  ];
  return (
    <div className="mt-4 grid grid-cols-4 gap-1.5 text-center">
      {steps.map((s, idx) => (
        <div key={s.label} className={`rounded-lg p-2 ${idx === 0 ? "bg-surface-alt" : s.loss && s.loss > 0 ? "bg-danger-soft/60" : "bg-success-soft/60"}`}>
          <span className="block text-[10px] text-muted">{s.label}</span>
          <b className="tabular-nums">{pct(s.margin)}</b>
          {s.loss !== null && <span className={`block text-[10px] tabular-nums ${s.loss > 0 ? "text-danger" : "text-success"}`}>{`\u200E${s.loss > 0 ? "−" : "+"}${amount(Math.abs(s.loss))}`}</span>}
        </div>
      ))}
    </div>
  );
}

function RepDrawer({ row, month, isCurrent, onClose, onNote }: { row: IntegrityRow; month: string; isCurrent: boolean; onClose: () => void; onNote?: () => void }) {
  const { open } = useWorkspace();
  const a = row.assessment;
  return (
    <Drawer open onClose={onClose} size="lg" title={`${row.repName} — ${fmtMonth(month)}`}
      subtitle={<span className="flex flex-wrap items-center gap-2"><Badge tone={verdictInfo[a.verdict].tone}>{verdictInfo[a.verdict].label}</Badge>{row.teamName ?? "بلا فريق"} · الهدف {amount(a.target)} · الفعلي {amount(a.actual)}</span>}
      footer={<>
        <Button icon={<ArrowLeft className="size-4" />} onClick={() => open({ key: `team.rep:${row.repId}`, screen: "team.rep", title: row.repName, params: { repId: row.repId, name: row.repName } })}>ملف المندوب</Button>
        {onNote && <Button variant="primary" icon={<NotebookPen className="size-4" />} onClick={onNote}>ملاحظة أداء</Button>}
      </>}>
      <div className="space-y-5">
        <div className="space-y-2.5">
          <AchievementBar label={`الإنجاز النقدي${isCurrent ? " (بالوتيرة)" : ""}`} value={a.cashAchievement} color="bg-[var(--sr-section-profit)]" />
          <AchievementBar label="إنجاز مزيج المنتجات" value={a.mixAchievement} color={a.gap >= 10 ? "bg-danger" : a.gap >= 5 ? "bg-warning" : "bg-success"} />
        </div>
        <section>
          <h3 className="mb-1 text-sm font-bold">من هامش مزيج الهدف إلى المحقق</h3>
          <MarginBridge a={a} />
        </section>
        <ul className="space-y-1 rounded-lg bg-surface-alt/60 p-3 text-sm">
          {a.reasons.map((reason) => <li key={reason} className="flex gap-2"><span className="mt-2 size-1.5 shrink-0 rounded-full bg-current opacity-50" />{reason}</li>)}
        </ul>
        <section>
          <h3 className="mb-1 text-sm font-bold">الفئات</h3>
          <table className="w-full text-sm">
            <thead className="text-xs text-muted"><tr>
              <th className="p-2 text-start font-medium">الفئة</th><th className="p-2 text-end font-medium">الهدف</th><th className="p-2 text-end font-medium">الفعلي</th>
              <th className="p-2 text-end font-medium">الإنجاز</th><th className="p-2 text-end font-medium">هامش الفئة</th>
            </tr></thead>
            <tbody>
              {a.categories.map((c) => (
                <tr key={c.category} className="border-t border-line">
                  <td className="p-2"><b>{c.category}</b>{!c.inTarget && <span className="block text-[11px] text-warning">خارج مزيج الهدف</span>}
                    <span className="block text-[11px] text-muted">حصته {pct(c.actualShare)} من مبيعاته{c.inTarget && ` مقابل ${pct(c.targetShare)} في الهدف`}</span></td>
                  <td className="p-2 text-end tabular-nums">{c.inTarget ? amount(c.target) : "—"}</td>
                  <td className="p-2 text-end tabular-nums">{amount(c.actual)}</td>
                  <td className={`p-2 text-end font-bold tabular-nums ${!c.inTarget ? "" : c.achievement < 90 ? "text-danger" : c.achievement > 110 ? "text-warning" : "text-success"}`}>{c.inTarget ? pct(c.achievement) : "—"}</td>
                  <td className="p-2 text-end tabular-nums">{pct(c.margin)}<span className="block text-[11px] text-muted">هامشه {pct(c.repMargin)}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="mt-2 text-xs text-muted">تجاوز الفئات منخفضة الهامش (بالأصفر) مع تقصير الفئات مرتفعة الهامش (بالأحمر) هو نمط البلوغ عبر الأصناف السهلة.</p>
        </section>
      </div>
    </Drawer>
  );
}

// ---------------------------------------------------------------------------
// الموزعون والوكلاء: هل يسحب الشريك الأصناف ضعيفة الهامش ويهمل الاستراتيجية؟
// ---------------------------------------------------------------------------

function PartnerMixView({ tabs }: { tabs: React.ReactNode }) {
  const period = usePeriod(90);
  const report = useQuery({ queryKey: ["profit", "partner-mix", period.from, period.to], queryFn: () => forecastApi.partnerMix(period.from, period.to), placeholderData: (p) => p });
  const [selected, setSelected] = useState<PartnerMixRow | null>(null);
  const r = report.data;
  return (
    <section className="space-y-5">
      <PageHeader title="كشف حقيقة الهوامش" breadcrumb={["الربحية", "كشف الأهداف والهوامش"]} icon={<ScanSearch className="size-5" />}
        subtitle={r ? `${periodText(r.from, r.to)} · مزيج مسحوبات كل شريك مقابل مزيج مبيعات الشركة` : "…"} actions={<PeriodPicker period={period} />} />
      {tabs}
      <HowItWorks>
        يُقارن مزيج كل شريك <b>بسعر القائمة قبل الخصم التجاري</b>، فيُعزل أثر اختياره للأصناف عن أثر شروط عقده: هامش مزيجه = حصة كل فئة من مسحوباته × هامشها في الشركة.
        الفرق عن متوسط الشركة × مسحوباته = مجمل الربح الذي يضيع بسبب الأصناف التي يسحبها وحدها.
      </HowItWorks>

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard label="يسحب الأصناف ضعيفة الهامش" value={r?.flagged ?? 0} tone="danger" icon={<AlertTriangle className="size-5" />} hint="ويهمل الاستراتيجية بفارق واضح" />
        <StatCard label="مجمل ربح يضيع بالمزيج" value={amount(r?.mixLoss ?? 0)} tone="warning" icon={<Coins className="size-5" />} hint="لدى كل الشركاء في الفترة" />
        <StatCard label="متوسط هامش الشركة" value={pct(r?.benchmarkMargin)} tone="info" icon={<ShieldCheck className="size-5" />} hint="بسعر القائمة، كل القنوات" />
        <StatCard label="الفئات الاستراتيجية" value={(r?.categories ?? []).filter((c) => c.strategic).length} tone="success" icon={<Crosshair className="size-5" />} hint="هامشها فوق متوسط الشركة" />
      </div>

      {r && r.categories.length > 0 && (
        <MarginChips title="هوامش الفئات في الشركة · الاستراتيجية بالأخضر" items={r.categories.map((c) => ({ category: c.category, margin: c.margin, good: c.strategic, note: `${pct(c.share)} من المبيعات` }))} />
      )}

      {report.isPending ? <Skeleton className="h-60" /> : !r || r.rows.length === 0 ? <Card><EmptyState icon={<Handshake className="size-6" />} title="لا مسحوبات شركاء في الفترة" /></Card> : (
        <DataTable columns={partnerColumns} rows={[...r.rows].sort((x, y) => y.assessment.mixLoss - x.assessment.mixLoss)} rowKey={(x) => x.partnerId}
          total={r.rows.length} page={1} pageSize={Math.max(r.rows.length, 1)} onPageChange={() => {}} onRowOpen={setSelected} exportName="partner-mix" quickSearch={false} />
      )}
      <Drawer open={!!selected} onClose={() => setSelected(null)} title={selected?.partnerName ?? ""}
        subtitle={selected && <span className="flex flex-wrap items-center gap-2"><Badge tone={mixVerdictInfo[selected.assessment.verdict].tone} dot>{mixVerdictInfo[selected.assessment.verdict].label}</Badge>{selected.territoryName ?? "بلا منطقة"} · مسحوبات {amount(selected.assessment.grossSales)}</span>}>
        {selected && <PartnerMixDetail row={selected} />}
      </Drawer>
    </section>
  );
}

const partnerColumns: Column<PartnerMixRow>[] = [
  {
    key: "partner", header: "الشريك", value: (x) => x.partnerName,
    render: (x) => <span><b className="flex items-center gap-1.5">{x.partnerName}<Badge tone={channelInfo[x.kind].tone}>{channelInfo[x.kind].label}</Badge></b><span className="text-xs text-muted">{x.territoryName ?? "بلا منطقة"}</span></span>,
  },
  {
    key: "margin", header: "هامش مزيجه / الشركة", value: (x) => x.assessment.mixMargin - x.assessment.benchmarkMargin,
    render: (x) => <span className="whitespace-nowrap tabular-nums"><b className={x.assessment.mixMargin < x.assessment.benchmarkMargin ? "text-danger" : "text-success"}>{pct(x.assessment.mixMargin)}</b> <span className="text-muted">/ {pct(x.assessment.benchmarkMargin)}</span></span>,
  },
  {
    key: "strategic", header: "الأصناف الاستراتيجية", value: (x) => x.assessment.strategicShare, mobile: false,
    render: (x) => <span className="whitespace-nowrap tabular-nums">{pct(x.assessment.strategicShare)} <span className="text-xs text-muted">مقابل {pct(x.assessment.companyStrategicShare)}</span></span>,
  },
  { key: "loss", header: "يضيع بالمزيج", value: (x) => x.assessment.mixLoss, render: (x) => <b className={`tabular-nums ${x.assessment.mixLoss > 0 ? "text-danger" : "text-success"}`}>{amount(x.assessment.mixLoss)}</b> },
  { key: "verdict", header: "الحكم", value: (x) => mixVerdictInfo[x.assessment.verdict].label, render: (x) => <Badge tone={mixVerdictInfo[x.assessment.verdict].tone} dot>{mixVerdictInfo[x.assessment.verdict].label}</Badge> },
];

/** تفصيل شريك (في اللوحة الجانبية): الهامش، والحصة الاستراتيجية، ومزيج الفئات، والأسباب. */
function PartnerMixDetail({ row }: { row: PartnerMixRow }) {
  const a = row.assessment;
  return (
      <div className="space-y-4">
        <div className="grid grid-cols-3 gap-2 text-center text-xs">
          <span className="rounded-lg bg-surface-alt p-2">هامش مزيجه<b className={`block text-sm tabular-nums ${a.mixMargin < a.benchmarkMargin ? "text-danger" : "text-success"}`}>{pct(a.mixMargin)}</b></span>
          <span className="rounded-lg bg-surface-alt p-2">متوسط الشركة<b className="block text-sm tabular-nums">{pct(a.benchmarkMargin)}</b></span>
          <span className={`rounded-lg p-2 ${a.mixLoss > 0 ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>يضيع بالمزيج<b className="block text-sm tabular-nums">{amount(a.mixLoss)}</b></span>
        </div>
        <div>
          <div className="mb-1 flex justify-between text-xs"><span>الأصناف الاستراتيجية من مسحوباته</span><span className="tabular-nums text-muted">{pct(a.strategicShare)} مقابل {pct(a.companyStrategicShare)} في الشركة</span></div>
          <div className="relative h-2 overflow-hidden rounded-full bg-surface-alt">
            <div className="h-full rounded-full bg-success" style={{ width: `${Math.min(100, a.strategicShare)}%` }} />
            <span className="absolute inset-y-0 w-0.5 bg-fg/60" style={{ insetInlineStart: `${Math.min(100, a.companyStrategicShare)}%` }} title="حصتها في الشركة" />
          </div>
        </div>
        <table className="w-full text-[13px]">
          <thead className="text-xs text-muted"><tr><th className="pb-1 text-start font-medium">الفئة</th><th className="pb-1 text-end font-medium">من مسحوباته</th><th className="pb-1 text-end font-medium">في الشركة</th><th className="pb-1 text-end font-medium">هامشها</th></tr></thead>
          <tbody>
            {a.categories.map((c) => (
              <tr key={c.category} className="border-t border-line">
                <td className="py-1.5">{c.category}{c.strategic && <span className="ms-1.5 text-[10px] font-semibold text-success">استراتيجية</span>}</td>
                <td className={`py-1.5 text-end tabular-nums ${!c.strategic && c.share > c.companyShare + 3 ? "font-semibold text-warning" : c.strategic && c.share < c.companyShare - 3 ? "font-semibold text-danger" : ""}`}>{pct(c.share)}</td>
                <td className="py-1.5 text-end tabular-nums text-muted">{pct(c.companyShare)}</td>
                <td className="py-1.5 text-end tabular-nums">{pct(c.margin)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {a.reasons.length > 0 && (
          <ul className="space-y-1 rounded-lg bg-surface-alt/60 p-3 text-sm">{a.reasons.map((x) => <li key={x} className="flex gap-2"><span className="mt-2 size-1.5 shrink-0 rounded-full bg-warning" />{x}</li>)}</ul>
        )}
      </div>
  );
}
