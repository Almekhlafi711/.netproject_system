import { useEffect, useMemo, useState, type ComponentType } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  AlarmClock, ArrowUpCircle, Briefcase, Check, CheckCircle2, ChevronLeft, ChevronRight, CircleDot, ExternalLink, FileText, Gauge, Handshake, Inbox, Lightbulb, ReceiptText, RotateCcw, ShieldCheck,
  Scale, Timer, Undo2, Wallet, X, type LucideProps,
} from "lucide-react";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { Badge, Field, TextArea } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { useWorkspace } from "../../workspace/workspace";
import { fmtDateTime, fmtNumber, fmtRelative } from "../../lib/format";
import {
  approvalsApi, decisionMessage, executionInfo, levelNames, outcomeInfo, pageCount, statusInfo, stepLabels, typeChips, watchingExecution, type ApprovalBox, type ApprovalCard,
  type ApprovalDecision,
} from "./approvals-api";

type TypeInfo = { label: string; icon: ComponentType<LucideProps>; color: string; screen?: (c: ApprovalCard) => { key: string; screen: string; title: string; params?: Record<string, string> } };

const types: Record<string, TypeInfo> = {
  SalesInvoice: { label: "فاتورة", icon: FileText, color: "var(--sr-section-sales)", screen: (c) => ({ key: `sales.invoice:${c.sourceId}`, screen: "sales.invoice", title: c.title, params: { id: c.sourceId } }) },
  SalesReturn: { label: "مرتجع", icon: Undo2, color: "#7c3aed", screen: () => ({ key: "sales.returns", screen: "sales.returns", title: "المرتجعات" }) },
  Expense: { label: "مصروف", icon: ReceiptText, color: "#ea580c", screen: () => ({ key: "field.expenses", screen: "field.expenses", title: "المصروفات" }) },
  DailyClosing: { label: "إغلاق يومي", icon: Wallet, color: "#0891b2", screen: () => ({ key: "field.closings", screen: "field.closings", title: "الإغلاقات اليومية" }) },
  Custody: { label: "عهدة", icon: Briefcase, color: "#16a34a", screen: () => ({ key: "field.custody", screen: "field.custody", title: "العهد والأصول" }) },
  Recommendation: { label: "توصية وقائية", icon: Lightbulb, color: "var(--sr-section-profit)", screen: () => ({ key: "profit.forecast", screen: "profit.forecast", title: "التنبؤ والتوصيات", params: { tab: "recommendations" } }) },
  TransferVariance: { label: "فرق استلام", icon: Scale, color: "var(--sr-section-inventory)", screen: (c) => ({ key: "inventory.variances", screen: "inventory.variances", title: "فروق الاستلام", params: { id: c.sourceId } }) },
  PartnerOrder: { label: "طلبية شريك", icon: Handshake, color: "var(--sr-section-dist)", screen: (c) => ({ key: `dist.order:${c.sourceId}`, screen: "dist.order", title: c.title, params: { id: c.sourceId } }) },
};
const typeOf = (t: string): TypeInfo => types[t] ?? { label: t, icon: ShieldCheck, color: "var(--sr-primary)" };

const boxes: { key: ApprovalBox; label: string }[] = [
  { key: "Mine", label: "بانتظار قراري" },
  { key: "Pending", label: "كل المعلّق" },
  { key: "Requested", label: "طلباتي" },
  { key: "History", label: "المحسوم" },
];

/**
 * مركز الاعتمادات (FR-38، UC-21) على طريقة صناديق القرار في SAP Fiori و ServiceNow:
 * قائمة الطلبات بمهلتها ومستواها ← تفاصيل الطلب ومسار المستويات وسجل خطواته ← القرار (اعتماد، إعادة، رفض).
 * الطلب يصعد المستويات حتى المطلوب بحسب مبلغه، ويُصعَّد آلياً إن تجاوز المهلة. وبعد القرار يُطبَّق أثره على المستند في
 * الخلفية خلال ثوانٍ («منفّذ»)، أو يتعذر فيبقى القرار ويظهر السبب (F2.2)؛ فتُحدَّث القائمة كل ثلاث ثوانٍ ما دام أثرُ قرارٍ حديث قيد التطبيق.
 * والصندوق صفحات من الخادم بمرشح النوع وعدد كل نوع فيه (F2.12).
 */
export function ApprovalsScreen() {
  const { open } = useWorkspace();
  const [box, setBox] = useState<ApprovalBox>("Mine");
  const [type, setType] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<string | null>(null);
  const [noteFor, setNoteFor] = useState<ApprovalDecision | null>(null);
  const stats = useQuery({ queryKey: ["gov", "approvals", "stats"], queryFn: approvalsApi.stats, refetchInterval: 30_000 });
  const list = useQuery({
    queryKey: ["gov", "approvals", box, type, page],
    queryFn: () => approvalsApi.list(box, type, page),
    // الصفحة السابقة تبقى حتى تصل التالية في الصندوق نفسه، وتبديل الصندوق يبدأ بهيكل التحميل
    placeholderData: (previous, query) => (query?.queryKey[2] === box ? previous : undefined),
    refetchInterval: (q) => (watchingExecution(q.state.data?.items) ? 3_000 : 20_000),
  });

  const items = useMemo(() => list.data?.items ?? [], [list.data]);
  const pages = pageCount(list.data);
  const chips = useMemo(() => typeChips(list.data?.byType, type), [list.data, type]);
  const current = items.find((c) => c.id === selected) ?? items[0];
  useEffect(() => { if (current && current.id !== selected) setSelected(current.id); }, [current, selected]);
  // حسم آخر طلب في آخر صفحة يُفرغها: نعود إلى آخر صفحة باقية
  useEffect(() => { if (list.data && !list.isPlaceholderData && page > pages) setPage(pages); }, [list.data, list.isPlaceholderData, page, pages]);
  const filter = (next: { box?: ApprovalBox; type?: string | null }) => {
    if (next.box !== undefined) setBox(next.box);
    if (next.type !== undefined) setType(next.type);
    setPage(1);
    setSelected(null);
  };

  const decide = useAction({
    run: ({ decision, note }: { decision: ApprovalDecision; note?: string }) => approvalsApi.decide(current!.id, decision, note),
    success: (r, v) => decisionMessage(r, v.decision),
    failure: "تعذر تنفيذ القرار",
    invalidate: [["gov"], ["sales"], ["field"], ["inventory"]],
    onSuccess: () => { setNoteFor(null); },
  });

  const s = stats.data;

  return (
    <section className="space-y-5">
      <PageHeader title="مركز الاعتمادات" breadcrumb={["الحوكمة", "الاعتمادات"]} icon={<ShieldCheck className="size-5" />}
        subtitle="كل عملية تتجاوز صلاحية منفذها تصل هنا بمستواها المطلوب، ولا يقرر أحد في طلبه (BR-02)، وتُصعَّد آلياً عند تجاوز المهلة" />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <StatCard style={stagger(0)} className="stagger" label="بانتظار قراري" value={String(s?.awaitingMe ?? "…")} icon={<Inbox className="size-5" />} tone="warning" onClick={() => filter({ box: "Mine" })} />
        <StatCard style={stagger(1)} className="stagger" label="متأخرة عن المهلة" value={String(s?.overdue ?? "…")} icon={<AlarmClock className="size-5" />} tone="danger" onClick={() => filter({ box: "Pending" })} />
        <StatCard style={stagger(2)} className="stagger" label="مُصعَّدة آلياً" value={String(s?.escalatedOpen ?? "…")} icon={<ArrowUpCircle className="size-5" />} tone="info" />
        <StatCard style={stagger(3)} className="stagger" label="حُسمت اليوم" value={String(s?.decidedToday ?? "…")} icon={<CheckCircle2 className="size-5" />} tone="success" onClick={() => filter({ box: "History" })} />
        <StatCard style={stagger(4)} className="stagger" label="متوسط زمن القرار" value={s ? `${fmtNumber(s.averageDecisionHours, 1)} س` : "…"} icon={<Gauge className="size-5" />} />
      </div>

      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(320px,420px)_minmax(0,1fr)]">
        <Card padded={false} className="overflow-hidden">
          <div className="flex gap-1 border-b border-line p-2">
            {boxes.map((b) => (
              <button key={b.key} onClick={() => filter({ box: b.key })}
                className={`flex-1 rounded-lg px-2 py-2 text-xs font-semibold transition ${box === b.key ? "bg-primary text-white" : "text-muted hover:bg-surface-alt"}`}>
                {b.label}
              </button>
            ))}
          </div>
          <div className="flex flex-wrap gap-1.5 border-b border-line px-3 py-2">
            <Chip active={!type} onClick={() => filter({ type: null })}>الكل ({chips.all})</Chip>
            {chips.counts.map((t) => <Chip key={t.type} active={type === t.type} onClick={() => filter({ type: t.type })} color={typeOf(t.type).color}>{typeOf(t.type).label} ({t.count})</Chip>)}
          </div>
          <ul className="max-h-[calc(100vh-380px)] min-h-64 divide-y divide-line overflow-auto">
            {list.isPending && [0, 1, 2].map((k) => <li key={k} className="p-4"><Skeleton className="h-16" /></li>)}
            {!list.isPending && items.length === 0 && <li><EmptyState icon={<Inbox className="size-6" />} title={box === "Mine" ? "لا شيء بانتظار قرارك" : "لا طلبات"} /></li>}
            {items.map((c, i) => {
              const t = typeOf(c.type);
              const active = c.id === current?.id;
              return (
                <li key={c.id} style={stagger(Math.min(i, 10))} className="stagger">
                  <button onClick={() => setSelected(c.id)} className={`relative flex w-full gap-3 px-4 py-3 text-start transition ${active ? "bg-primary-soft/60" : "hover:bg-surface-alt"}`}>
                    {active && <span className="absolute inset-y-0 start-0 w-1 rounded-e bg-primary" />}
                    <span className="grid size-10 shrink-0 place-items-center rounded-xl" style={{ background: `color-mix(in oklab, ${t.color} 14%, transparent)`, color: t.color }}><t.icon className="size-5" /></span>
                    <span className="min-w-0 flex-1">
                      <span className="flex items-start justify-between gap-2">
                        <span className="truncate text-sm font-semibold">{c.title}</span>
                        <span className="shrink-0 text-sm font-bold tabular-nums">{fmtNumber(c.amount, 0)}</span>
                      </span>
                      <span className="mt-0.5 block truncate text-xs text-muted">{c.reason}</span>
                      <span className="mt-1.5 flex items-center justify-between gap-2">
                        <LevelDots current={c.currentLevel} required={c.requiredLevel} status={c.status} />
                        {c.status === "Pending" ? <Sla card={c} /> : <Badge tone={outcomeInfo(c).tone}>{outcomeInfo(c).label}</Badge>}
                      </span>
                    </span>
                  </button>
                </li>
              );
            })}
          </ul>
          {list.data && (
            <div className="flex items-center justify-between border-t border-line px-4 py-2 text-[13px] text-muted">
              <span className="tabular-nums">{fmtNumber(list.data.totalCount, 0)} طلب</span>
              {pages > 1 && (
                <div className="flex items-center gap-1">
                  <button type="button" disabled={page <= 1} onClick={() => { setPage(page - 1); setSelected(null); }} aria-label="الصفحة السابقة" className="grid size-[30px] place-items-center rounded hover:bg-surface-alt disabled:opacity-40"><ChevronRight className="size-4" /></button>
                  <span className="min-w-12 text-center tabular-nums">{page} / {pages}</span>
                  <button type="button" disabled={page >= pages} onClick={() => { setPage(page + 1); setSelected(null); }} aria-label="الصفحة التالية" className="grid size-[30px] place-items-center rounded hover:bg-surface-alt disabled:opacity-40"><ChevronLeft className="size-4" /></button>
                </div>
              )}
            </div>
          )}
        </Card>

        {current ? (
          <Card key={current.id} className="animate-in space-y-5">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div>
                <div className="flex items-center gap-2">
                  <Badge tone="slate">{typeOf(current.type).label}</Badge>
                  <Badge tone={statusInfo[current.status].tone} dot>{statusInfo[current.status].label}</Badge>
                  {current.execution !== "None" && <Badge tone={executionInfo[current.execution].tone}>{executionInfo[current.execution].label}</Badge>}
                  {current.escalationCount > 0 && <Badge tone="red">صُعِّد {current.escalationCount}×</Badge>}
                </div>
                <h2 className="mt-2 text-xl font-bold">{current.title}</h2>
                <p className="text-sm text-muted">من {current.requestedByName} · {fmtDateTime(current.requestedAtUtc)}{current.reference && <> · <span dir="ltr" className="whitespace-nowrap font-mono">{current.reference}</span></>}</p>
              </div>
              {typeOf(current.type).screen && (
                <Button size="sm" icon={<ExternalLink className="size-3.5" />} onClick={() => open(typeOf(current.type).screen!(current))}>فتح المستند</Button>
              )}
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <Metric label="المبلغ الحاكم للاعتماد" value={`${fmtNumber(current.amount, 0)} ر.ي`} strong />
              <Metric label="قيمة المستند" value={`${fmtNumber(current.documentValue, 0)} ر.ي`} />
              <Metric label={current.status === "Pending" ? "المهلة" : "حُسم"} value={current.status === "Pending" ? fmtDateTime(current.dueAtUtc) : current.decidedAtUtc ? fmtDateTime(current.decidedAtUtc) : "—"} alert={current.overdue} />
            </div>

            {current.execution === "Failed" && (
              <p role="alert" className="rounded-lg bg-danger-soft px-3 py-2 text-sm text-danger">
                القرار محفوظ، لكن أثره لم يُطبَّق على المستند: {current.executionError ?? "سبب غير معروف"}
              </p>
            )}

            <div className="rounded-xl bg-surface-alt p-4">
              <p className="mb-1 text-xs font-semibold text-muted">السبب</p>
              <p className="text-sm">{current.reason}</p>
            </div>

            <LevelPath card={current} />

            <div>
              <h3 className="mb-3 font-bold">سجل الطلب</h3>
              <ol className="relative space-y-4 border-s-2 border-line ps-5">
                {current.steps.map((st, i) => (
                  <li key={i} className="relative">
                    <span className={`absolute -start-[1.72rem] top-0.5 grid size-5 place-items-center rounded-full ring-4 ring-surface ${stepTone(st.action)}`}><CircleDot className="size-3" /></span>
                    <p className="text-sm"><b>{stepLabels[st.action] ?? st.action}</b> · {st.actorName} <span className="text-xs text-faint">({st.levelName})</span></p>
                    {st.note && <p className="mt-0.5 rounded-lg bg-surface-alt px-2.5 py-1.5 text-xs">«{st.note}»</p>}
                    <p className="text-[11px] text-faint">{fmtDateTime(st.atUtc)}</p>
                  </li>
                ))}
              </ol>
            </div>

            {current.canDecide && (
              <div className="sticky bottom-0 -mx-5 -mb-5 flex flex-wrap gap-2 border-t border-line bg-surface/95 p-4 backdrop-blur">
                <Button variant="primary" className="flex-1" icon={<Check className="size-4" />} loading={decide.isPending && !noteFor} onClick={() => decide.mutate({ decision: "Approve" })}>
                  {current.currentLevel >= current.requiredLevel ? "اعتماد نهائي وتنفيذ" : "اعتماد وإحالة للمستوى التالي"}
                </Button>
                <Button icon={<RotateCcw className="size-4" />} onClick={() => setNoteFor("Return")}>إعادة للتعديل</Button>
                <Button variant="danger" icon={<X className="size-4" />} onClick={() => setNoteFor("Reject")}>رفض</Button>
              </div>
            )}
            {current.status === "Pending" && !current.canDecide && (
              <p className="rounded-lg bg-info-soft px-3 py-2 text-sm text-info">
                {current.isMine ? "طلبك بانتظار القرار — سيصلك إشعار فور حسمه." : `الطلب الآن لدى ${current.currentLevelName}.`}
              </p>
            )}
          </Card>
        ) : !list.isPending && <Card><EmptyState icon={<ShieldCheck className="size-6" />} title="اختر طلباً" /></Card>}
      </div>

      <NoteModal decision={noteFor} loading={decide.isPending} onClose={() => setNoteFor(null)} onSubmit={(note) => decide.mutate({ decision: noteFor!, note })} />
    </section>
  );
}

function stepTone(action: string) {
  return action === "Approved" || action === "Executed" ? "bg-success text-white" : action === "Rejected" || action === "ExecutionFailed" ? "bg-danger text-white"
    : action === "Escalated" ? "bg-warning text-white" : action === "Returned" ? "bg-info text-white" : "bg-primary text-white";
}

function Chip({ active, onClick, children, color }: { active: boolean; onClick: () => void; children: React.ReactNode; color?: string }) {
  return (
    <button onClick={onClick} className={`rounded-full px-2.5 py-1 text-[11px] font-semibold transition ${active ? "text-white" : "bg-surface-alt text-muted hover:text-fg"}`}
      style={active ? { background: color ?? "var(--sr-primary)" } : undefined}>
      {children}
    </button>
  );
}

function Metric({ label, value, strong, alert }: { label: string; value: string; strong?: boolean; alert?: boolean }) {
  return (
    <div className={`rounded-xl px-4 py-3 ${strong ? "bg-primary text-white" : alert ? "bg-danger-soft text-danger" : "bg-surface-alt"}`}>
      <p className={`text-[11px] ${strong ? "text-white/70" : "text-muted"}`}>{label}</p>
      <p className="font-bold tabular-nums">{value}</p>
    </div>
  );
}

/** نقاط المستويات المختصرة في القائمة: المكتمل ممتلئ، والحالي ينبض، والمطلوب حده الأخير. */
function LevelDots({ current, required, status }: { current: number; required: number; status: string }) {
  return (
    <span className="flex items-center gap-1" title={`المستوى ${current} من ${required}`}>
      {[1, 2, 3].slice(0, Math.max(required, 1)).map((l) => {
        const done = status === "Approved" || l < current;
        const now = status === "Pending" && l === current;
        return <span key={l} className={`h-1.5 w-5 rounded-full ${done ? "bg-success" : now ? "animate-pulse bg-warning" : "bg-line-strong"}`} />;
      })}
    </span>
  );
}

/** المهلة المتبقية قبل التصعيد الآلي. */
function Sla({ card }: { card: ApprovalCard }) {
  if (card.overdue) return <span className="inline-flex items-center gap-1 rounded-full bg-danger-soft px-2 py-0.5 text-[11px] font-bold text-danger"><AlarmClock className="size-3" />متأخر</span>;
  return <span className="inline-flex items-center gap-1 text-[11px] text-muted"><Timer className="size-3" />يُصعَّد {fmtRelative(card.dueAtUtc)}</span>;
}

/** مسار المستويات الكامل: من أين بدأ، وأين هو الآن، وإلى أي مستوى يجب أن يصل. */
function LevelPath({ card }: { card: ApprovalCard }) {
  return (
    <div>
      <h3 className="mb-3 font-bold">مسار الاعتماد</h3>
      <div className="flex items-center">
        {levelNames.map((name, i) => {
          const level = i + 1;
          const needed = level <= card.requiredLevel;
          const done = card.status === "Approved" ? needed : level < card.currentLevel && needed;
          const now = card.status === "Pending" && level === card.currentLevel;
          const decider = card.steps.filter((s) => s.action === "Approved" && s.level === level).at(-1);
          return (
            <div key={name} className="flex flex-1 items-center last:flex-none">
              <div className={`flex flex-col items-center text-center ${needed ? "" : "opacity-35"}`}>
                <span className={`grid size-10 place-items-center rounded-full text-sm font-bold ring-4 ${done ? "bg-success text-white ring-success/20" : now ? "bg-warning text-white ring-warning/25" : "bg-surface-alt text-muted ring-transparent"}`}>
                  {done ? <Check className="size-5" /> : level}
                </span>
                <span className="mt-1.5 text-xs font-semibold">{name}</span>
                <span className="text-[10px] text-faint">{decider ? decider.actorName : now ? "الآن" : needed ? "مطلوب" : "غير مطلوب"}</span>
              </div>
              {level < 3 && <span className={`mx-2 mb-8 h-0.5 flex-1 rounded ${done ? "bg-success" : "bg-line"}`} />}
            </div>
          );
        })}
      </div>
    </div>
  );
}

function NoteModal({ decision, loading, onClose, onSubmit }: { decision: ApprovalDecision | null; loading: boolean; onClose: () => void; onSubmit: (note: string) => void }) {
  const [note, setNote] = useState("");
  useEffect(() => { if (decision) setNote(""); }, [decision]);
  return (
    <Modal open={!!decision} onClose={onClose} title={decision === "Reject" ? "رفض الطلب" : "إعادة الطلب للتعديل"}
      footer={<><Button onClick={onClose}>إلغاء</Button><Button variant={decision === "Reject" ? "danger-solid" : "primary"} loading={loading} disabled={!note.trim()} onClick={() => onSubmit(note.trim())}>تأكيد</Button></>}>
      <Field label={decision === "Reject" ? "سبب الرفض" : "ما المطلوب تعديله؟"} required>
        <TextArea value={note} onChange={(e) => setNote(e.target.value)} placeholder="يصل لصاحب الطلب ويُحفظ في سجله" />
      </Field>
    </Modal>
  );
}
