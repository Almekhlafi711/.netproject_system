import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  AlertOctagon, ArrowLeft, Footprints, Gauge, NotebookPen, ReceiptText, ScanSearch, Store, TrendingUp, Trophy, UserRound, Users,
} from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtMonth } from "../../lib/format";
import { useWorkspace } from "../../workspace/workspace";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { SignedBarChart, WaterfallChart } from "../../components/ui/charts";
import { Badge } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { amount, compact, pct, profitApi, profitChain, verdictInfo, type IntegrityRow, type RankRow } from "../profitability/profit-api";
import { MarginPill, PeriodPicker, periodText, usePeriod } from "../profitability/profit-common";
import { RankShift } from "../profitability/profit-dashboard";
import { NoteComposer } from "../notes/notes-screens";
import { kindInfo, notesApi, statusInfo, topicLabel, type RepNoteSummary } from "../notes/notes-api";

// ============================================================================
// أداء الفريق وملف المندوب (UC-29): لكل مندوب في النطاق صافي ربحه الحقيقي وترتيبه بالمبيعات مقابل الربح، وحكم
// كشف الأهداف (FR-28)، وملاحظات المشرف المفتوحة والمتأخرة — في مكان واحد يقرر منه المشرف من يحتاج توجيهاً.
// ============================================================================

const initials = (name: string) => name.split(" ").filter(Boolean).slice(0, 2).map((p) => p[0]).join("");

export function TeamPerformanceScreen() {
  const { user } = useAuth();
  const period = usePeriod(30);
  const f = { from: period.from, to: period.to };
  const canProfit = can(user, Permissions.profitability.read);
  const canNotes = can(user, Permissions.notifications.notesRead);
  const ranking = useQuery({ queryKey: ["profit", "ranking", "Rep", f], queryFn: () => profitApi.ranking("Rep", f), enabled: canProfit, placeholderData: (p) => p });
  const integrity = useQuery({ queryKey: ["profit", "integrity", "default"], queryFn: () => profitApi.integrity(), enabled: canProfit });
  const notes = useQuery({ queryKey: ["notes", "summary"], queryFn: notesApi.summary, enabled: canNotes });
  const [noteFor, setNoteFor] = useState<{ id: string; name: string } | null>(null);

  // اتحاد المناديب من المصادر الثلاثة: من له مبيعات، ومن له هدف، ومن في نطاق الملاحظات
  const reps = new Map<string, { id: string; name: string; rank?: RankRow; target?: IntegrityRow; notes?: RepNoteSummary }>();
  for (const r of ranking.data?.rows ?? []) if (r.id) reps.set(r.id, { id: r.id, name: r.name, rank: r });
  for (const t of integrity.data?.rows ?? []) reps.set(t.repId, { ...(reps.get(t.repId) ?? { id: t.repId, name: t.repName }), target: t });
  for (const n of notes.data ?? []) reps.set(n.repId, { ...(reps.get(n.repId) ?? { id: n.repId, name: n.repName }), notes: n });
  const list = [...reps.values()].sort((a, b) => (b.rank?.statement.netProfit ?? -Infinity) - (a.rank?.statement.netProfit ?? -Infinity));
  const loading = (canProfit && ranking.isPending) || (canNotes && notes.isPending);
  const teamProfit = list.reduce((s, r) => s + (r.rank?.statement.netProfit ?? 0), 0);
  const teamSales = list.reduce((s, r) => s + (r.rank?.statement.netSales ?? 0), 0);

  return (
    <section className="space-y-5">
      <PageHeader title="أداء الفريق" breadcrumb={["فريق المبيعات", "أداء الفريق"]} icon={<Users className="size-5" />}
        subtitle={ranking.data ? `${periodText(ranking.data.from, ranking.data.to)} · ${list.length} مندوب في نطاقك` : `${list.length} مندوب في نطاقك`}
        actions={canProfit && <PeriodPicker period={period} />} />

      {canProfit && (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
          <StatCard label="صافي مبيعات المناديب" value={amount(teamSales)} icon={<TrendingUp className="size-5" />} />
          <StatCard label="صافي ربحهم الحقيقي" value={amount(teamProfit)} tone={teamProfit < 0 ? "danger" : "success"} icon={<Trophy className="size-5" />} hint={pct(teamSales ? (teamProfit / teamSales) * 100 : 0)} />
          <StatCard label={`كشف الأهداف (${integrity.data ? fmtMonth(integrity.data.month) : "…"})`} value={integrity.data?.flagged ?? 0} tone="warning" icon={<ScanSearch className="size-5" />} hint="بلغوا الهدف بطريقة مكلفة" />
          {canNotes && <StatCard label="ملاحظات مفتوحة" value={(notes.data ?? []).reduce((s, n) => s + n.open, 0)} tone="info" icon={<NotebookPen className="size-5" />}
            hint={`${(notes.data ?? []).reduce((s, n) => s + n.overdue, 0)} متأخرة المتابعة`} />}
        </div>
      )}

      {loading ? <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">{[0, 1, 2, 3].map((x) => <Skeleton key={x} className="h-72 !rounded-2xl" />)}</div>
        : list.length === 0 ? <EmptyState icon={<Users className="size-6" />} title="لا مناديب في نطاقك" />
        : (
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
            {list.map((r, i) => <RepTile key={r.id} rep={r} index={i} onNote={can(user, Permissions.notifications.notesWrite) ? () => setNoteFor({ id: r.id, name: r.name }) : undefined} />)}
          </div>
        )}

      {noteFor && <NoteComposer open onClose={() => setNoteFor(null)} repId={noteFor.id} repName={noteFor.name} />}
    </section>
  );
}

function RepTile({ rep, index, onNote }: {
  rep: { id: string; name: string; rank?: RankRow; target?: IntegrityRow; notes?: RepNoteSummary }; index: number; onNote?: () => void;
}) {
  const { open } = useWorkspace();
  const s = rep.rank?.statement;
  const a = rep.target?.assessment;
  return (
    <Card className="stagger" style={stagger(Math.min(index, 10))}>
      <div className="flex items-start gap-3">
        <span className="grid size-11 shrink-0 place-items-center rounded-full bg-[var(--sr-section-team)]/15 text-sm font-black text-[var(--sr-section-team)]">{initials(rep.name)}</span>
        <div className="min-w-0 flex-1">
          <p className="truncate font-bold">{rep.name}</p>
          <p className="text-xs text-muted">{rep.target?.teamName ?? "—"}</p>
        </div>
        {rep.rank && <RankShift sales={rep.rank.salesRank} profit={rep.rank.profitRank} />}
      </div>

      {s && (
        <div className="mt-3 grid grid-cols-3 gap-2 text-center">
          <span className="rounded-lg bg-surface-alt p-2"><span className="block text-[11px] text-muted">صافي المبيعات</span><b className="tabular-nums">{compact(s.netSales)}</b></span>
          <span className="rounded-lg bg-surface-alt p-2"><span className="block text-[11px] text-muted">صافي الربح</span><b className={`tabular-nums ${s.netProfit < 0 ? "text-danger" : ""}`}>{compact(s.netProfit)}</b></span>
          <span className="rounded-lg bg-surface-alt p-2"><span className="block text-[11px] text-muted">الهامش</span><MarginPill value={s.netMargin} /></span>
        </div>
      )}

      {a && (
        <div className="mt-3 rounded-lg bg-surface-alt/70 p-2.5">
          <div className="flex items-center justify-between gap-2 text-xs">
            <span className="text-muted">الهدف: نقدي <b className="tabular-nums text-fg">{pct(a.cashAchievement)}</b> · مزيج <b className="tabular-nums text-fg">{pct(a.mixAchievement)}</b></span>
            <Badge tone={verdictInfo[a.verdict].tone}>{verdictInfo[a.verdict].label}</Badge>
          </div>
        </div>
      )}

      {rep.notes && (
        <div className="mt-2 flex flex-wrap gap-1.5 text-xs">
          {rep.notes.total === 0 ? <span className="text-faint">لا ملاحظات أداء</span> : <>
            {rep.notes.praise > 0 && <Badge tone="green">{rep.notes.praise} إشادة</Badge>}
            {rep.notes.coaching > 0 && <Badge tone="blue">{rep.notes.coaching} توجيه</Badge>}
            {rep.notes.warnings > 0 && <Badge tone="red">{rep.notes.warnings} تنبيه</Badge>}
            {rep.notes.open > 0 && <Badge tone="amber">{rep.notes.open} مفتوحة</Badge>}
            {rep.notes.overdue > 0 && <Badge tone="red">{rep.notes.overdue} متأخرة</Badge>}
          </>}
        </div>
      )}

      <div className="mt-4 flex flex-wrap gap-2">
        <Button size="sm" variant="primary" icon={<UserRound className="size-3.5" />} onClick={() => open({ key: `team.rep:${rep.id}`, screen: "team.rep", title: rep.name, params: { repId: rep.id, name: rep.name } })}>ملف المندوب</Button>
        {onNote && <Button size="sm" icon={<NotebookPen className="size-3.5" />} onClick={onNote}>ملاحظة</Button>}
      </div>
    </Card>
  );
}

// ---------------------------------------------------------------------------

/** ملف المندوب (360): سلسلة ربحه، واتجاهه اليومي، وأربح عملائه وأخسرهم، ومزيج فئاته، وحكم الهدف، وملاحظات المشرف. */
export function Rep360Screen({ params }: { params?: Record<string, string> }) {
  const repId = params?.repId ?? "";
  const { user } = useAuth();
  const { open } = useWorkspace();
  const period = usePeriod(30);
  const f = { from: period.from, to: period.to, repId };
  const [composing, setComposing] = useState(false);
  const overview = useQuery({ queryKey: ["profit", "overview", f], queryFn: () => profitApi.overview(f), enabled: !!repId, placeholderData: (p) => p });
  const customers = useQuery({ queryKey: ["profit", "ranking", "Customer", f], queryFn: () => profitApi.ranking("Customer", f), enabled: !!repId });
  const categories = useQuery({ queryKey: ["profit", "ranking", "Category", f], queryFn: () => profitApi.ranking("Category", f), enabled: !!repId });
  const team = useQuery({ queryKey: ["profit", "ranking", "Rep", { from: period.from, to: period.to }], queryFn: () => profitApi.ranking("Rep", { from: period.from, to: period.to }) });
  const integrity = useQuery({ queryKey: ["profit", "integrity", "default"], queryFn: () => profitApi.integrity() });
  const canNotes = can(user, Permissions.notifications.notesRead);
  const notes = useQuery({ queryKey: ["notes", "list", repId, ""], queryFn: () => notesApi.list(repId), enabled: canNotes && !!repId });
  const o = overview.data;
  const s = o?.statement;
  const rank = team.data?.rows.find((r) => r.id === repId);
  const target = integrity.data?.rows.find((r) => r.repId === repId);
  const name = params?.name ?? rank?.name ?? "المندوب";
  const customerRows = (customers.data?.rows ?? []).filter((r) => r.id);
  // تقسيم متنافٍ: الرابح بهامش 3% فأكثر، والخاسر أو الضعيف دونه — فلا يظهر عميل في القائمتين
  const weak = (r: RankRow) => r.statement.netProfit < 0 || r.statement.netMargin < 3;
  const best = customerRows.filter((r) => !weak(r)).slice(0, 5);
  const worst = [...customerRows].reverse().filter(weak).slice(0, 5);
  const catMax = Math.max(...(categories.data?.rows ?? []).map((c) => c.statement.netSales), 1);

  return (
    <section className="space-y-5">
      <PageHeader title={name} breadcrumb={["فريق المبيعات", "ملف المندوب", name]} icon={<UserRound className="size-5" />}
        subtitle={o ? <span className="flex flex-wrap items-center gap-2">{periodText(o.from, o.to)}{rank && <>· الترتيب <RankShift sales={rank.salesRank} profit={rank.profitRank} /> من {team.data?.rows.filter((r) => r.id).length}</>}</span> : "…"}
        actions={<>
          <PeriodPicker period={period} />
          {can(user, Permissions.notifications.notesWrite) && <Button variant="primary" icon={<NotebookPen className="size-4" />} onClick={() => setComposing(true)}>ملاحظة أداء</Button>}
        </>} />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <StatCard label="صافي المبيعات" value={amount(s?.netSales ?? 0)} icon={<TrendingUp className="size-5" />} />
        <StatCard label="صافي الربح الحقيقي" value={amount(s?.netProfit ?? 0)} tone={(s?.netProfit ?? 0) < 0 ? "danger" : "success"} icon={<Trophy className="size-5" />} hint={pct(s?.netMargin)} />
        <StatCard label="تكلفة خدمته" value={amount(s?.costToServe ?? 0)} tone="warning" icon={<Gauge className="size-5" />} hint={s ? `${pct(s.netSales ? (s.costToServe / s.netSales) * 100 : 0)} من مبيعاته` : undefined} />
        <StatCard label="فواتير خاسرة" value={o ? `${o.lossInvoices} من ${o.invoices}` : "…"} tone="danger" icon={<AlertOctagon className="size-5" />}
          onClick={() => open({ key: `profit.operations:loss:${repId}`, screen: "profit.operations", title: `خاسرة ${name}`, params: { repId, lossOnly: "true" } })} />
        <StatCard label="زيارات بلا بيع" value={o?.visitsWithoutSale ?? 0} tone="info" icon={<Footprints className="size-5" />} hint={o ? `عملاء اشتروا: ${o.customers}` : undefined} />
      </div>

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1.4fr_1fr]">
        <Card>
          <h3 className="mb-2 font-bold">سلسلة صافي ربحه</h3>
          {s ? <WaterfallChart steps={profitChain(s)} format={compact} base={s.netSales} height={240} totalColor="var(--sr-section-team)" /> : <Skeleton className="h-60" />}
        </Card>
        <Card>
          <h3 className="mb-2 font-bold">صافي الربح اليومي</h3>
          {o ? <SignedBarChart height={240} format={amount} data={o.trend.map((d) => ({ label: fmtDate(d.date, { day: "numeric", month: "short" }), value: d.netProfit, detail: `مبيعات ${amount(d.netSales)}` }))} /> : <Skeleton className="h-60" />}
        </Card>
      </div>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card>
          <h3 className="mb-3 flex items-center gap-2 font-bold"><Store className="size-4 text-success" />أربح عملائه</h3>
          {best.length === 0 ? <p className="text-sm text-faint">لا عملاء بهامش صافٍ 3% فأكثر في الفترة.</p> : <CustomerList rows={best} />}
        </Card>
        <Card>
          <h3 className="mb-3 flex items-center gap-2 font-bold"><Store className="size-4 text-danger" />عملاء يخسر معهم أو بهامش ضعيف</h3>
          {worst.length === 0 ? <p className="text-sm text-faint">لا عملاء خاسرون في الفترة.</p> : <CustomerList rows={worst} />}
        </Card>
        <Card>
          <h3 className="mb-3 font-bold">مزيج فئاته</h3>
          <ul className="space-y-2.5">
            {(categories.data?.rows ?? []).filter((c) => c.statement.netSales > 0).map((c) => (
              <li key={c.name}>
                <div className="mb-1 flex justify-between text-xs"><span>{c.name}</span><span className="tabular-nums text-muted">{compact(c.statement.netSales)} · مجمل {pct(c.statement.grossMargin)}</span></div>
                <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className="h-full rounded-full bg-[var(--sr-section-team)]" style={{ width: `${(c.statement.netSales / catMax) * 100}%` }} /></div>
              </li>
            ))}
          </ul>
        </Card>
      </div>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        <Card>
          <div className="mb-3 flex items-center justify-between gap-2">
            <h3 className="flex items-center gap-2 font-bold"><ScanSearch className="size-4" />الهدف ({integrity.data ? fmtMonth(integrity.data.month) : "…"})</h3>
            {target && <Badge tone={verdictInfo[target.assessment.verdict].tone}>{verdictInfo[target.assessment.verdict].label}</Badge>}
          </div>
          {!target ? <p className="text-sm text-faint">لا هدف لهذا الشهر.</p> : (
            <>
              <div className="grid grid-cols-2 gap-2 text-center text-sm">
                <span className="rounded-lg bg-surface-alt p-2">الإنجاز النقدي<b className="block text-lg tabular-nums">{pct(target.assessment.cashAchievement)}</b></span>
                <span className="rounded-lg bg-surface-alt p-2">إنجاز المزيج<b className="block text-lg tabular-nums">{pct(target.assessment.mixAchievement)}</b></span>
              </div>
              <ul className="mt-3 space-y-1 text-sm">{target.assessment.reasons.map((r) => <li key={r}>• {r}</li>)}</ul>
              <Button size="sm" className="mt-3" icon={<ArrowLeft className="size-3.5" />} onClick={() => open({ key: "profit.integrity", screen: "profit.integrity", title: "كشف الأهداف" })}>كشف الأهداف كاملاً</Button>
            </>
          )}
        </Card>
        {canNotes && (
          <Card>
            <h3 className="mb-3 flex items-center gap-2 font-bold"><NotebookPen className="size-4" />ملاحظات الأداء ({notes.data?.length ?? 0})</h3>
            {(notes.data ?? []).length === 0 ? <p className="text-sm text-faint">لا ملاحظات.</p> : (
              <ol className="space-y-3 border-s-2 border-line ps-4">
                {notes.data!.slice(0, 6).map((n) => (
                  <li key={n.id} className="text-sm">
                    <span className="flex flex-wrap items-center gap-1.5"><Badge tone={kindInfo[n.kind].tone}>{kindInfo[n.kind].label}</Badge><span className="text-xs text-muted">{topicLabel[n.topic]} · {fmtDate(n.createdAtUtc)}</span><Badge tone={statusInfo[n.status].tone}>{statusInfo[n.status].label}</Badge></span>
                    <p className="mt-1 line-clamp-2">{n.body}</p>
                    {n.repReply && <p className="text-xs text-info">ردّه: {n.repReply}</p>}
                  </li>
                ))}
              </ol>
            )}
            <Button size="sm" className="mt-3" icon={<ArrowLeft className="size-3.5" />} onClick={() => open({ key: `team.notes:${repId}`, screen: "team.notes", title: `ملاحظات ${name}`, params: { repId } })}>كل ملاحظاته</Button>
          </Card>
        )}
      </div>

      <div className="flex flex-wrap gap-2">
        <Button icon={<ReceiptText className="size-4" />} onClick={() => open({ key: `profit.operations:${repId}`, screen: "profit.operations", title: `عمليات ${name}`, params: { repId } })}>ربحية عملياته</Button>
      </div>

      {composing && <NoteComposer open onClose={() => setComposing(false)} repId={repId} repName={name} />}
    </section>
  );
}

function CustomerList({ rows }: { rows: RankRow[] }) {
  const { open } = useWorkspace();
  return (
    <ul className="space-y-1.5">
      {rows.map((c) => (
        <li key={c.id ?? c.name}>
          <button onClick={() => c.id && open({ key: `crm.customer:${c.id}`, screen: "crm.customer", title: c.name, params: { id: c.id } })}
            className="flex w-full items-center justify-between gap-2 rounded-lg bg-surface-alt px-3 py-2 text-sm hover:bg-primary-soft/50">
            <span className="min-w-0 truncate">{c.name}</span>
            <span className="flex shrink-0 items-center gap-2 tabular-nums"><b className={c.statement.netProfit < 0 ? "text-danger" : ""}>{compact(c.statement.netProfit)}</b><MarginPill value={c.statement.netMargin} /></span>
          </button>
        </li>
      ))}
    </ul>
  );
}
