import { useEffect, useMemo, useRef, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  CalendarDays, Check, CircleCheck, Copy, GripVertical, MapPinned, Plus, Save, Search, Send, Shuffle, Sparkles, Trash2, Undo2, Waypoints,
} from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, TextArea } from "../../components/ui/fields";
import { Skeleton } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { LazyMap } from "../../components/map/lazy-map";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { segmentOf, type Segment } from "../customers/customers-api";
import { useOpenPlan } from "./plans-screen";
import {
  datesBetween, dayName, periodLabels, planningApi, purposeOf, purposes, shortDate, statusInfo,
  type PlanStatus, type PoolCustomer, type Stop, type VisitPurpose,
} from "./planning-api";
import { TimeInput } from "../../components/ui/date-picker";

interface EditStop { key: string; date: string; customerId: string; customerCode: string; customerName: string; purpose: VisitPurpose; plannedTime: string; latitude: number | null; longitude: number | null }

const steps: PlanStatus[] = ["Draft", "PendingApproval", "Published"];

/** المسافة بالكيلومتر بين نقطتين (Haversine) لترتيب الزيارات بأقصر مسار تقريبي. */
function km(a: { latitude: number | null; longitude: number | null }, b: { latitude: number | null; longitude: number | null }) {
  if (a.latitude == null || a.longitude == null || b.latitude == null || b.longitude == null) return 0;
  const r = (x: number) => (x * Math.PI) / 180;
  const dLat = r(b.latitude - a.latitude);
  const dLng = r(b.longitude - a.longitude);
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(r(a.latitude)) * Math.cos(r(b.latitude)) * Math.sin(dLng / 2) ** 2;
  return 6371 * 2 * Math.asin(Math.sqrt(h));
}

/** أقرب جار: من الزيارة الأولى إلى الأقرب منها، وهكذا. تقريب جيد وسريع لمسار يوم المندوب. */
function nearestOrder<T extends { latitude: number | null; longitude: number | null }>(items: T[]): T[] {
  if (items.length < 3) return items;
  const rest = items.slice(1);
  const ordered = [items[0]!];
  while (rest.length) {
    const last = ordered.at(-1)!;
    let best = 0;
    rest.forEach((c, i) => { if (km(last, c) < km(last, rest[best]!)) best = i; });
    ordered.push(rest.splice(best, 1)[0]!);
  }
  return ordered;
}

const routeKm = (stops: EditStop[]) => stops.slice(1).reduce((sum, s, i) => sum + km(stops[i]!, s), 0);

/**
 * محرر خطة السير: شريط أيام الفترة ← زيارات اليوم المختار مرتبة بالسحب ← خريطة مسار اليوم.
 * على اليمين عملاء المندوب (مع عدد مرات زيارة كل عميل في الخطة) لإضافتهم بنقرة.
 * التوزيع التلقائي وترتيب أقصر مسار يوفّران على المشرف معظم العمل اليدوي.
 */
export function PlanEditorScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const openPlan = useOpenPlan();
  const detail = useQuery({ queryKey: ["planning", "plan", id], queryFn: () => planningApi.plan(id), enabled: !!id });
  const plan = detail.data?.plan;
  const canEdit = !!plan?.canEdit;
  const pool = useQuery({ queryKey: ["planning", "pool", plan?.repId], queryFn: () => planningApi.repCustomers(plan!.repId), enabled: canEdit });

  const [stops, setStops] = useState<EditStop[]>([]);
  const [dirty, setDirty] = useState(false);
  const [day, setDay] = useState("");
  const [search, setSearch] = useState("");
  const [returning, setReturning] = useState(false);
  const dragKey = useRef<string | null>(null);

  const days = useMemo(() => (plan ? datesBetween(plan.startDate, plan.endDate) : []), [plan]);

  useEffect(() => {
    if (!detail.data) return;
    setStops(detail.data.stops.map(toEdit));
    setDirty(false);
    setDay((d) => (d && days.includes(d) ? d : days[0] ?? ""));
  }, [detail.data, days]);

  const dayStops = stops.filter((s) => s.date === day);
  const visitsPerCustomer = useMemo(() => stops.reduce<Record<string, number>>((m, s) => ({ ...m, [s.customerId]: (m[s.customerId] ?? 0) + 1 }), {}), [stops]);
  const segmentByCustomer = useMemo(() => Object.fromEntries((pool.data ?? []).map((c) => [c.id, c.segment as Segment])), [pool.data]);

  const change = (next: EditStop[]) => {
    setStops(next);
    setDirty(true);
  };

  const add = (c: PoolCustomer) => {
    if (dayStops.some((s) => s.customerId === c.id)) return;
    change([...stops, { key: crypto.randomUUID(), date: day, customerId: c.id, customerCode: c.code, customerName: c.name, purpose: "Sales", plannedTime: "", latitude: c.latitude, longitude: c.longitude }]);
  };

  const reorderDay = (ordered: EditStop[]) => change([...stops.filter((s) => s.date !== day), ...ordered]);

  const moveTo = (fromKey: string, toKey: string) => {
    const list = [...dayStops];
    const from = list.findIndex((s) => s.key === fromKey);
    const to = list.findIndex((s) => s.key === toKey);
    if (from < 0 || to < 0 || from === to) return;
    const [item] = list.splice(from, 1);
    list.splice(to, 0, item!);
    reorderDay(list);
  };

  /** توزيع العملاء غير المخططين على أيام العمل بالتناوب (الجمعة عطلة)، ثم ترتيب كل يوم بأقصر مسار. */
  const autoDistribute = () => {
    const work = days.filter((d) => new Date(d).getDay() !== 5);
    const unplanned = (pool.data ?? []).filter((c) => !visitsPerCustomer[c.id]);
    if (!work.length || !unplanned.length) {
      toast.info("لا عملاء غير مخططين", "كل عملاء المندوب في الخطة.");
      return;
    }
    const added: EditStop[] = unplanned.map((c, i) => ({
      key: crypto.randomUUID(), date: work[i % work.length]!, customerId: c.id, customerCode: c.code, customerName: c.name,
      purpose: "Sales", plannedTime: "", latitude: c.latitude, longitude: c.longitude,
    }));
    const all = [...stops, ...added];
    change(work.flatMap((d) => nearestOrder(all.filter((s) => s.date === d))).concat(all.filter((s) => !work.includes(s.date))));
    toast.success(`وُزّع ${added.length} عميلاً على ${work.length} أيام`, "رُتّب كل يوم بأقصر مسار تقريبي. راجع ثم احفظ.");
  };

  const save = useAction({
    run: () => planningApi.setStops(id, days.flatMap((d) => stops.filter((s) => s.date === d).map((s, i) => ({
      date: d, sequence: i + 1, customerId: s.customerId, purpose: s.purpose, plannedTime: s.plannedTime ? `${s.plannedTime}:00` : null,
    })))),
    success: "حُفظت الخطة",
    failure: "تعذر الحفظ",
    invalidate: [["planning"]],
  });

  const submit = useAction({
    run: async () => {
      if (dirty) await save.mutateAsync();
      return planningApi.submit(id);
    },
    success: (status) => [status === "Published" ? "نُشرت الخطة للمندوب" : "رُفعت الخطة للاعتماد", status === "Published" ? "السياسة الحالية لا تشترط الاعتماد." : "ستصل لمدير المبيعات."],
    failure: "تعذر الرفع",
    invalidate: [["planning"]],
  });

  const approve = useAction({
    run: () => planningApi.review(id, true),
    success: "اعتُمدت الخطة ونُشرت للمندوب 🎉",
    failure: "تعذر الاعتماد",
    invalidate: [["planning"]],
  });

  const copy = useAction({
    run: () => planningApi.copy(id),
    success: () => ["نُسخت الخطة للفترة التالية", "مسودة جديدة بنفس توزيع الأيام."],
    failure: "تعذر النسخ",
    invalidate: [["planning"]],
    onSuccess: (newId) => { openPlan({ id: newId, title: `نسخة ${plan?.repName ?? ""}` }); },
  });

  useShortcut(Shortcuts.save, () => dirty && canEdit && save.mutate(), { enabled: canEdit });

  if (detail.isPending) return <div className="space-y-4"><Skeleton className="h-28 !rounded-2xl" /><Skeleton className="h-96 !rounded-xl" /></div>;
  if (!plan) return <EmptyState title="الخطة غير موجودة أو خارج نطاقك" description={detail.error ? errorMessage(detail.error) : undefined} />;

  const filteredPool = (pool.data ?? []).filter((c) => !search.trim() || c.name.includes(search.trim()) || c.code.includes(search.trim()));
  const points = dayStops.filter((s) => s.latitude != null && s.longitude != null)
    .map((s, i) => ({ id: s.key, lat: s.latitude!, lng: s.longitude!, color: purposeOf(s.purpose).color, title: `${i + 1}. ${s.customerName}`, subtitle: purposeOf(s.purpose).label, label: String(dayStops.indexOf(s) + 1) }));
  const stepIndex = plan.status === "Returned" ? 0 : steps.indexOf(plan.status);

  return (
    <section className="space-y-4">
      {/* ===== الرأس: العنوان ومراحل الحالة والإجراءات ===== */}
      <div className="animate-in rounded-2xl bg-surface p-5 shadow-card ring-1 ring-line">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h1 className="text-xl font-bold">{plan.title}</h1>
              <Badge tone={statusInfo[plan.status].tone} dot>{statusInfo[plan.status].label}</Badge>
            </div>
            <p className="mt-1 text-sm text-muted">{periodLabels[plan.period]} · {plan.repName} · {shortDate(plan.startDate)}{plan.startDate !== plan.endDate && ` ← ${shortDate(plan.endDate)}`} · أعدّها {plan.preparedByName}</p>
            {plan.reviewNote && <p className={`mt-2 rounded-lg px-3 py-1.5 text-xs font-semibold ${plan.status === "Returned" ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>{plan.reviewedByName}: «{plan.reviewNote}»</p>}
          </div>
          <div className="flex flex-wrap gap-2">
            {canEdit && <Button icon={<Shuffle className="size-4" />} onClick={autoDistribute}>توزيع تلقائي</Button>}
            {canEdit && <Button icon={<Save className="size-4" />} loading={save.isPending} disabled={!dirty} onClick={() => save.mutate()} title="Ctrl+S">حفظ</Button>}
            {canEdit && <Button variant="primary" icon={<Send className="size-4" />} loading={submit.isPending} disabled={!stops.length} onClick={() => submit.mutate()}>رفع الخطة</Button>}
            {plan.canApprove && <Button variant="primary" icon={<Check className="size-4" />} loading={approve.isPending} onClick={() => approve.mutate()}>اعتماد ونشر</Button>}
            {plan.canApprove && <Button variant="danger" icon={<Undo2 className="size-4" />} onClick={() => setReturning(true)}>إعادة للتعديل</Button>}
            {plan.status === "Published" && <Button icon={<Copy className="size-4" />} loading={copy.isPending} onClick={() => copy.mutate()}>نسخ للفترة التالية</Button>}
          </div>
        </div>

        {/* مراحل الخطة */}
        <ol className="mt-5 flex items-center gap-2">
          {steps.map((s, i) => (
            <li key={s} className="flex flex-1 items-center gap-2">
              <span className={`grid size-7 shrink-0 place-items-center rounded-full text-xs font-bold transition ${i <= stepIndex ? "bg-primary text-primary-fg" : "bg-surface-alt text-faint"}`}>
                {i < stepIndex || plan.status === "Published" ? <CircleCheck className="size-4" /> : i + 1}
              </span>
              <span className={`text-xs ${i <= stepIndex ? "font-semibold" : "text-faint"}`}>{statusInfo[s].label}</span>
              {i < steps.length - 1 && <span className={`h-0.5 flex-1 rounded ${i < stepIndex ? "bg-primary" : "bg-line"}`} />}
            </li>
          ))}
        </ol>
      </div>

      {/* ===== شريط الأيام ===== */}
      <div className="flex gap-2 overflow-x-auto pb-1">
        {days.map((d) => {
          const count = stops.filter((s) => s.date === d).length;
          const friday = new Date(d).getDay() === 5;
          return (
            <button key={d} onClick={() => setDay(d)}
              className={`flex min-w-24 shrink-0 flex-col items-center rounded-xl px-3 py-2 ring-1 transition ${day === d ? "bg-primary text-primary-fg ring-primary" : friday ? "bg-surface-alt text-faint ring-line" : "bg-surface ring-line hover:bg-surface-alt"}`}>
              <span className="text-xs">{dayName(d)}</span>
              <span className="text-sm font-bold">{shortDate(d)}</span>
              <span className={`mt-1 rounded-full px-2 text-[11px] font-bold ${day === d ? "bg-white/20" : count ? "bg-primary-soft text-primary" : "text-faint"}`}>{count} زيارة</span>
            </button>
          );
        })}
      </div>

      <div className={`grid gap-4 ${canEdit ? "xl:grid-cols-[280px_minmax(0,1fr)_minmax(0,1.1fr)]" : "xl:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]"}`}>
        {/* ===== عملاء المندوب ===== */}
        {canEdit && (
          <Card padded={false} className="flex max-h-[600px] flex-col">
            <div className="border-b border-line p-3">
              <p className="mb-2 text-sm font-bold">عملاء المندوب ({pool.data?.length ?? 0})</p>
              <div className="relative">
                <Search className="pointer-events-none absolute start-2.5 top-1/2 size-4 -translate-y-1/2 text-faint" />
                <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="بحث…" className="w-full rounded-lg bg-surface-alt py-2 pe-2 ps-8 text-sm outline-none focus:ring-2 focus:ring-primary/20" />
              </div>
            </div>
            <ul className="flex-1 divide-y divide-line overflow-auto">
              {pool.isPending && <li className="p-3"><Skeleton className="h-8" /></li>}
              {filteredPool.map((c) => {
                const inDay = dayStops.some((s) => s.customerId === c.id);
                const visits = visitsPerCustomer[c.id] ?? 0;
                return (
                  <li key={c.id} className="flex items-center gap-2 px-3 py-2">
                    <span className="size-2.5 shrink-0 rounded-full" style={{ background: segmentOf(c.segment as Segment).color }} />
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-sm font-medium">{c.name}</span>
                      <span className={`text-[11px] ${visits ? "text-success" : "text-warning"}`}>{visits ? `${visits} زيارة في الخطة` : "غير مخطط"}</span>
                    </span>
                    <button disabled={inDay || !day} onClick={() => add(c)} aria-label={`إضافة ${c.name}`}
                      className="grid size-7 place-items-center rounded-lg bg-primary-soft text-primary transition hover:bg-primary hover:text-primary-fg disabled:opacity-30">
                      {inDay ? <Check className="size-4" /> : <Plus className="size-4" />}
                    </button>
                  </li>
                );
              })}
            </ul>
          </Card>
        )}

        {/* ===== زيارات اليوم ===== */}
        <Card padded={false} className="flex max-h-[600px] min-w-0 flex-col">
          <div className="flex items-center justify-between border-b border-line px-4 py-3">
            <div>
              <p className="flex items-center gap-2 font-bold"><CalendarDays className="size-4 text-primary" />{day && `${dayName(day)} ${shortDate(day)}`}</p>
              <p className="text-xs text-muted">{dayStops.length} زيارة · مسار تقريبي {routeKm(dayStops).toFixed(1)} كم</p>
            </div>
            {canEdit && dayStops.length > 2 && (
              <Button size="sm" icon={<Waypoints className="size-3.5" />} onClick={() => { reorderDay(nearestOrder(dayStops)); toast.info("رُتّبت الزيارات بأقصر مسار تقريبي"); }}>أقصر مسار</Button>
            )}
          </div>
          <ol className="flex-1 space-y-2 overflow-auto p-3">
            {dayStops.length === 0 && (
              <li><EmptyState icon={<Sparkles className="size-6" />} title="لا زيارات في هذا اليوم" description={canEdit ? "أضف عملاء من القائمة، أو استخدم «توزيع تلقائي»." : undefined} /></li>
            )}
            {dayStops.map((s, i) => {
              const purpose = purposeOf(s.purpose);
              return (
                <li key={s.key} draggable={canEdit}
                  onDragStart={() => { dragKey.current = s.key; }}
                  onDragOver={(e) => e.preventDefault()}
                  onDrop={() => { if (dragKey.current) moveTo(dragKey.current, s.key); dragKey.current = null; }}
                  className="animate-scale-in flex items-center gap-3 rounded-xl bg-surface-alt/60 p-2.5 ring-1 ring-line transition hover:ring-primary/30">
                  {canEdit && <GripVertical className="size-4 shrink-0 cursor-grab text-faint" aria-hidden />}
                  <span className="grid size-7 shrink-0 place-items-center rounded-full text-xs font-bold text-white" style={{ background: purpose.color }}>{i + 1}</span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-semibold">{s.customerName}</span>
                    <span className="flex items-center gap-1.5 text-[11px] text-faint">
                      <span dir="ltr" className="whitespace-nowrap font-mono">{s.customerCode}</span>
                      {segmentByCustomer[s.customerId] && <span>· {segmentOf(segmentByCustomer[s.customerId]!).label}</span>}
                    </span>
                  </span>
                  {canEdit ? (
                    <>
                      <select value={s.purpose} aria-label="غرض الزيارة" onChange={(e) => change(stops.map((x) => (x.key === s.key ? { ...x, purpose: e.target.value as VisitPurpose } : x)))}
                        className="rounded-lg border border-line bg-surface px-1.5 py-1 text-xs outline-none">
                        {purposes.map((p) => <option key={p.value} value={p.value}>{p.label}</option>)}
                      </select>
                      <TimeInput value={s.plannedTime} aria-label="الموعد" onChange={(e) => change(stops.map((x) => (x.key === s.key ? { ...x, plannedTime: e.target.value } : x)))}
                        className="!w-24 !py-1 text-xs" />
                      <button onClick={() => change(stops.filter((x) => x.key !== s.key))} aria-label="حذف الزيارة" className="rounded p-1 text-faint hover:bg-danger-soft hover:text-danger"><Trash2 className="size-4" /></button>
                    </>
                  ) : (
                    <span className="flex items-center gap-2 text-xs">
                      <Badge tone="slate">{purpose.label}</Badge>
                      {s.plannedTime && <span dir="ltr" className="text-muted">{s.plannedTime}</span>}
                    </span>
                  )}
                </li>
              );
            })}
          </ol>
        </Card>

        {/* ===== خريطة المسار ===== */}
        <Card padded={false} className="overflow-hidden">
          <div className="flex items-center justify-between border-b border-line px-4 py-3">
            <p className="flex items-center gap-2 font-bold"><MapPinned className="size-4 text-primary" />مسار اليوم</p>
            <div className="flex gap-3 text-[11px] text-muted">{purposes.map((p) => <span key={p.value} className="flex items-center gap-1"><span className="size-2 rounded-full" style={{ background: p.color }} />{p.label}</span>)}</div>
          </div>
          <div className="p-3">
            <LazyMap height={520} points={points} route />
          </div>
        </Card>
      </div>

      <ReturnModal open={returning} onClose={() => setReturning(false)} planId={id} />
    </section>
  );
}

function toEdit(s: Stop): EditStop {
  return {
    key: s.id, date: s.date, customerId: s.customerId, customerCode: s.customerCode, customerName: s.customerName,
    purpose: s.purpose, plannedTime: s.plannedTime?.slice(0, 5) ?? "", latitude: s.latitude, longitude: s.longitude,
  };
}

function ReturnModal({ open, onClose, planId }: { open: boolean; onClose: () => void; planId: string }) {
  const [reason, setReason] = useState("");
  const send = useAction({
    run: () => planningApi.review(planId, false, reason),
    success: () => ["أُعيدت الخطة للتعديل", "يرى المشرف ملاحظتك في رأس الخطة."],
    failure: "تعذر التنفيذ",
    invalidate: [["planning"]],
    onSuccess: () => {
      setReason("");
      onClose();
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title="إعادة الخطة للتعديل" submitLabel="إعادة"
      submitting={send.isPending} canSubmit={!!reason.trim()} onSubmit={() => send.mutate()} danger>
      <Field label="ما المطلوب تعديله؟" required><TextArea value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: عملاء حدة يُزارون الثلاثاء لا الأحد…" /></Field>
    </FormModal>
  );
}
