import { useState, type ReactNode } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { AlarmClock, CheckCheck, MessageSquareQuote, NotebookPen, Plus, Reply, UserRound } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, toIso } from "../../lib/format";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { DateInput } from "../../components/ui/date-picker";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { kindInfo, notesApi, statusInfo, topicLabel, type NoteKind, type NoteStatus, type NoteTopic, type NoteView } from "./notes-api";

// ============================================================================
// ملاحظات الأداء (FR-39 / UC-29): المشرف يكتب لمناديب فريقه (ومدير المبيعات لفرعه) إشادة أو توجيهاً أو تنبيهاً،
// بمرجع ما بُنيت عليه وموعد متابعة؛ المندوب يطّلع ويرد؛ والمشرف يغلق المتابعة بنتيجتها. كل خطوة تصل الطرف الآخر لحظياً.
// ============================================================================

const kinds: NoteKind[] = ["Praise", "Coaching", "Warning"];

/** كاتب الملاحظة: يُفتح من شاشة الملاحظات أو من كشف الأهداف/ملف المندوب بمعطيات جاهزة. */
export function NoteComposer({
  open, onClose, repId: initialRep, repName, topic: initialTopic, reference: initialReference, body: initialBody, kind: initialKind,
}: {
  open: boolean; onClose: () => void; repId?: string; repName?: string; topic?: NoteTopic; reference?: string; body?: string; kind?: NoteKind;
}) {
  const reps = useQuery({ queryKey: ["notes", "summary"], queryFn: notesApi.summary, enabled: open && !initialRep });
  const [repId, setRepId] = useState(initialRep ?? "");
  const [kind, setKind] = useState<NoteKind>(initialKind ?? "Coaching");
  const [topic, setTopic] = useState<NoteTopic>(initialTopic ?? "Sales");
  const [body, setBody] = useState(initialBody ?? "");
  const [reference, setReference] = useState(initialReference ?? "");
  const [followUp, setFollowUp] = useState("");
  const target = initialRep ?? repId;
  const save = useAction({
    run: () => notesApi.create({ repId: target, kind, topic, body, reference: reference || undefined, followUpOn: followUp || undefined }),
    success: () => ["أُرسلت الملاحظة", "وصلت المندوب لحظياً في جرس الإشعارات"],
    failure: "تعذر الإرسال",
    invalidate: [["notes"]],
    onSuccess: () => {
      setBody("");
      setFollowUp("");
      onClose();
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title={repName ? `ملاحظة أداء لـ ${repName}` : "ملاحظة أداء جديدة"} submitLabel="إرسال"
      submitIcon={<NotebookPen className="size-4" />} submitting={save.isPending} canSubmit={!!target && !!body.trim()} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        {!initialRep && (
          <Field label="المندوب" required>
            <SelectInput value={repId} onChange={(e) => setRepId(e.target.value)} placeholder="اختر مندوباً من نطاقك"
              options={(reps.data ?? []).map((r) => ({ value: r.repId, label: r.repName }))} />
          </Field>
        )}
        <div>
          <span className="mb-1.5 block text-sm font-medium">النوع</span>
          <div className="flex rounded-lg bg-surface-alt p-0.5">
            {kinds.map((k) => (
              <button key={k} type="button" onClick={() => setKind(k)}
                className={`flex-1 rounded-md px-3 py-1.5 text-sm font-medium ${kind === k ? "bg-surface shadow-sm" : "text-muted hover:text-fg"}`}>{kindInfo[k].label}</button>
            ))}
          </div>
        </div>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label="المحور"><SelectInput value={topic} onChange={(e) => setTopic(e.target.value as NoteTopic)} options={Object.entries(topicLabel).map(([v, l]) => ({ value: v, label: l }))} /></Field>
          <Field label="موعد المتابعة" hint="اختياري؛ تظهر الملاحظة متأخرة إن تجاوزته دون إغلاق"><DateInput value={followUp} min={toIso(new Date())} onChange={(e) => setFollowUp(e.target.value)} /></Field>
        </div>
        <Field label="نص الملاحظة" required><TextArea rows={4} value={body} onChange={(e) => setBody(e.target.value)} maxLength={2000} placeholder="ما الملاحظ؟ وما المطلوب تحديداً؟" /></Field>
        <Field label="المرجع" hint="ما بُنيت عليه: تقرير، شهر هدف، رقم فاتورة…"><TextInput value={reference} onChange={(e) => setReference(e.target.value)} maxLength={200} /></Field>
      </div>
    </FormModal>
  );
}

/** بطاقة ملاحظة بدورة حياتها: كتابتها ← اطلاع المندوب ورده ← إغلاق المتابعة بنتيجتها. */
function NoteCard({ note, index, actions, showRep }: { note: NoteView; index: number; actions?: ReactNode; showRep?: boolean }) {
  return (
    <Card className="stagger" style={stagger(Math.min(index, 10))}>
      <div className="flex flex-wrap items-center gap-2">
        <Badge tone={kindInfo[note.kind].tone}>{kindInfo[note.kind].label}</Badge>
        <Badge tone="slate">{topicLabel[note.topic]}</Badge>
        {showRep && <span className="flex items-center gap-1 text-sm font-bold"><UserRound className="size-3.5" />{note.repName}</span>}
        <span className="ms-auto"><Badge tone={statusInfo[note.status].tone} dot>{statusInfo[note.status].label}</Badge></span>
      </div>
      <p className="mt-3 whitespace-pre-line text-sm leading-7">{note.body}</p>
      <div className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-xs text-muted">
        <span>{note.authorName} · {fmtDateTime(note.createdAtUtc)}</span>
        {note.reference && <span>المرجع: {note.reference}</span>}
        {note.followUpOn && <span className={note.overdue ? "flex items-center gap-1 font-bold text-danger" : ""}>{note.overdue && <AlarmClock className="size-3.5" />}المتابعة {fmtDate(note.followUpOn)}{note.overdue && " (متأخرة)"}</span>}
      </div>
      {(note.acknowledgedAtUtc || note.resolvedAtUtc) && (
        <ol className="mt-3 space-y-2 border-s-2 border-line ps-3 text-sm">
          {note.acknowledgedAtUtc && (
            <li><span className="text-xs text-muted">اطّلع المندوب · {fmtDateTime(note.acknowledgedAtUtc)}</span>{note.repReply && <p className="flex gap-1.5"><MessageSquareQuote className="mt-1 size-3.5 shrink-0 text-info" />{note.repReply}</p>}</li>
          )}
          {note.resolvedAtUtc && (
            <li><span className="text-xs text-muted">أغلقها {note.resolvedByName} · {fmtDateTime(note.resolvedAtUtc)}</span>{note.outcome && <p className="flex gap-1.5"><CheckCheck className="mt-1 size-3.5 shrink-0 text-success" />{note.outcome}</p>}</li>
          )}
        </ol>
      )}
      {actions && <div className="mt-3 flex justify-end gap-2">{actions}</div>}
    </Card>
  );
}

function TextPrompt({ open, title, label, hint, confirm, loading, onClose, onSubmit }: {
  open: boolean; title: string; label: string; hint?: string; confirm: string; loading: boolean; onClose: () => void; onSubmit: (text: string) => void;
}) {
  const [text, setText] = useState("");
  return (
    <FormModal open={open} onClose={onClose} title={title} submitLabel={<>{confirm}</>}
      submitting={loading} onSubmit={() => { onSubmit(text); setText(""); }}>
      <Field label={label} hint={hint}><TextArea rows={3} value={text} onChange={(e) => setText(e.target.value)} maxLength={1000} /></Field>
    </FormModal>
  );
}

// ---------------------------------------------------------------------------

/** ملاحظات فريقي: ملخص كل مندوب في النطاق، والملاحظات بحالاتها، وكتابة جديدة وإغلاق المتابعة. */
export function PerformanceNotesScreen({ params }: { params?: Record<string, string> }) {
  const { user } = useAuth();
  const [repId, setRepId] = useState(params?.repId ?? "");
  const [status, setStatus] = useState<NoteStatus | "">("");
  const [composing, setComposing] = useState(false);
  const [resolving, setResolving] = useState<NoteView | null>(null);
  const summary = useQuery({ queryKey: ["notes", "summary"], queryFn: notesApi.summary });
  const notes = useQuery({ queryKey: ["notes", "list", repId, status], queryFn: () => notesApi.list(repId || undefined, status || undefined) });
  const canWrite = can(user, Permissions.notifications.notesWrite);
  const resolve = useAction({
    run: ({ id, text }: { id: string; text: string }) => notesApi.resolve(id, text || undefined),
    success: () => ["أُغلقت المتابعة", "أُشعر المندوب بالنتيجة"],
    failure: "تعذر الإغلاق",
    invalidate: [["notes"]],
    onSuccess: () => { setResolving(null); },
  });
  const selectedRep = summary.data?.find((r) => r.repId === repId);

  return (
    <section className="space-y-4">
      <PageHeader title="ملاحظات الأداء" breadcrumb={["فريق المبيعات", "ملاحظات الأداء"]} icon={<NotebookPen className="size-5" />}
        subtitle="إشادة أو توجيه أو تنبيه لمناديب نطاقك، بمرجعه وموعد متابعته، ورد المندوب ونتيجة المتابعة"
        actions={canWrite && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setComposing(true)}>ملاحظة جديدة</Button>} />

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-[18rem_1fr]">
        <Card padded={false} className="h-fit">
          <button onClick={() => setRepId("")} className={`flex w-full items-center justify-between border-b border-line p-3 text-sm ${!repId ? "bg-primary-soft font-bold text-primary" : "hover:bg-surface-alt"}`}>
            كل المناديب<span className="tabular-nums">{summary.data?.reduce((s, r) => s + r.total, 0) ?? 0}</span>
          </button>
          {summary.isPending && <Skeleton className="m-3 h-32" />}
          <ul>
            {summary.data?.map((r) => (
              <li key={r.repId}>
                <button onClick={() => setRepId(r.repId)} className={`w-full border-b border-line p-3 text-start ${repId === r.repId ? "bg-primary-soft" : "hover:bg-surface-alt"}`}>
                  <span className="flex items-center justify-between gap-2"><b className="text-sm">{r.repName}</b><span className="text-xs tabular-nums text-muted">{r.total}</span></span>
                  <span className="mt-1 flex flex-wrap gap-1">
                    {r.praise > 0 && <Badge tone="green">{r.praise} إشادة</Badge>}
                    {r.coaching > 0 && <Badge tone="blue">{r.coaching} توجيه</Badge>}
                    {r.warnings > 0 && <Badge tone="red">{r.warnings} تنبيه</Badge>}
                    {r.open > 0 && <Badge tone="amber">{r.open} مفتوحة</Badge>}
                    {r.overdue > 0 && <Badge tone="red">{r.overdue} متأخرة</Badge>}
                    {r.total === 0 && <span className="text-[11px] text-faint">لا ملاحظات</span>}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </Card>

        <div className="space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Tabs active={status} onChange={setStatus} tabs={[{ key: "" as const, label: "الكل" }, { key: "Open", label: "بانتظار الاطلاع" }, { key: "Acknowledged", label: "قيد المتابعة" }, { key: "Resolved", label: "المغلقة" }]} />
            {selectedRep && canWrite && <Button size="sm" icon={<NotebookPen className="size-3.5" />} onClick={() => setComposing(true)}>ملاحظة لـ {selectedRep.repName}</Button>}
          </div>
          {notes.isPending ? <Skeleton className="h-40" /> : (notes.data ?? []).length === 0 ? (
            <EmptyState icon={<NotebookPen className="size-6" />} title="لا ملاحظات" description={canWrite ? "اكتب أول ملاحظة: إشادة بإنجاز، أو توجيه محدد بموعد متابعة." : undefined} />
          ) : (
            notes.data!.map((n, i) => (
              <NoteCard key={n.id} note={n} index={i} showRep={!repId}
                actions={canWrite && n.status !== "Resolved" && <Button size="sm" variant="primary" icon={<CheckCheck className="size-3.5" />} onClick={() => setResolving(n)}>إغلاق المتابعة</Button>} />
            ))
          )}
        </div>
      </div>

      {composing && <NoteComposer open onClose={() => setComposing(false)} repId={selectedRep?.repId} repName={selectedRep?.repName} />}
      <TextPrompt open={!!resolving} title={`إغلاق متابعة ملاحظة ${resolving?.repName ?? ""}`} label="نتيجة المتابعة" hint="تصل المندوب مع الإغلاق"
        confirm="إغلاق" loading={resolve.isPending} onClose={() => setResolving(null)} onSubmit={(text) => resolving && resolve.mutate({ id: resolving.id, text })} />
    </section>
  );
}

// ---------------------------------------------------------------------------

/** ملاحظاتي (المندوب): ما كتبه المشرف، والاطلاع والرد مرة واحدة. */
export function MyNotesScreen() {
  const [replying, setReplying] = useState<NoteView | null>(null);
  const notes = useQuery({ queryKey: ["notes", "mine"], queryFn: () => notesApi.mine() });
  const ack = useAction({
    run: ({ id, text }: { id: string; text: string }) => notesApi.acknowledge(id, text || undefined),
    success: () => ["سُجل اطلاعك", "وصل ردك للمشرف"],
    failure: "تعذر التسجيل",
    invalidate: [["notes"]],
    onSuccess: () => { setReplying(null); },
  });
  const list = notes.data ?? [];
  const open = list.filter((n) => n.status === "Open").length;

  return (
    <section className="space-y-4">
      <PageHeader title="ملاحظاتي" breadcrumb={["فريق المبيعات", "ملاحظاتي"]} icon={<NotebookPen className="size-5" />}
        subtitle={open ? `${open} ملاحظة بانتظار اطلاعك` : "ملاحظات المشرف على أدائك وردودك عليها"} />
      {notes.isPending ? <Skeleton className="h-40" /> : list.length === 0 ? (
        <EmptyState icon={<NotebookPen className="size-6" />} title="لا ملاحظات بعد" description="تظهر هنا ملاحظات المشرف وتصلك في جرس الإشعارات فور كتابتها." />
      ) : (
        <div className="grid grid-cols-1 gap-3 lg:grid-cols-2">
          {list.map((n, i) => (
            <NoteCard key={n.id} note={n} index={i}
              actions={n.status === "Open" && <Button size="sm" variant="primary" icon={<Reply className="size-3.5" />} onClick={() => setReplying(n)}>اطّلعت وأرد</Button>} />
          ))}
        </div>
      )}
      <TextPrompt open={!!replying} title="الاطلاع على الملاحظة" label="ردك (اختياري)" hint="يُسجل اطلاعك ويصل ردك للمشرف مرة واحدة"
        confirm="تأكيد الاطلاع" loading={ack.isPending} onClose={() => setReplying(null)} onSubmit={(text) => replying && ack.mutate({ id: replying.id, text })} />
    </section>
  );
}
