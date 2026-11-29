import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ReceiptText, ShoppingCart, CheckCircle2, Clock, Crosshair, Flag, LogIn, LogOut, MapPin, Navigation, Play, Plus, Satellite, ShieldCheck, Square, TriangleAlert } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { useCollect, useOpenPos } from "../sales/sales-nav";
import { useWorkspace } from "../../workspace/workspace";
import { financeApi } from "./finance-api";
import { ExpenseModal } from "./finance-screens";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Field, SelectInput, TextArea } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { Skeleton, stagger } from "../../components/ui/motion";
import { LazyMap } from "../../components/map/lazy-map";
import { clock, fieldApi, meters, minutesText, outcomeInfo, type FieldCustomer, type Position, type StopView, type VisitOutcome } from "./field-api";
import { LOCALE } from "../../lib/format";

/** وضع العرض: متاح في بيئة التطوير فقط، يضع موقعك عند العميل ويُعلَّم «محاكى» كما يجب (BR-11). */
const DEMO = import.meta.env.DEV;

/**
 * تطبيق المندوب الميداني (في المتصفح إلى حين تطبيق الهاتف): بدء الرحلة ← خطة اليوم مرتبة ←
 * وصول بتحقق جغرافي ← انصراف بنتيجة ← إقفال الرحلة. الموقع يُلتقط بتكرار السياسة ويُرسل دفعات.
 */
export function MyFieldScreen({ params }: { params?: Record<string, string> }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const [addingExpense, setAddingExpense] = useState(false);
  const expenseLimit = useQuery({ queryKey: ["field", "expenses", "limit"], queryFn: () => financeApi.expenses(), enabled: addingExpense, staleTime: 300_000 });
  const openPos = useOpenPos();
  const collect = useCollect();
  const queryClient = useQueryClient();
  const day = useQuery({ queryKey: ["field", "my-day"], queryFn: fieldApi.myDay, refetchInterval: 60_000 });
  const [gps, setGps] = useState<{ position: Position | null; error: string | null }>({ position: null, error: null });
  const [demo, setDemo] = useState(false);
  const [checkIn, setCheckIn] = useState<FieldCustomer | null>(null);
  const [checkingOut, setCheckingOut] = useState(false);
  const [picking, setPicking] = useState(false);
  const buffer = useRef<Position[]>([]);
  const d = day.data;
  const tripOpen = d?.trip?.status === "Open";

  // التقاط الموقع باستمرار والرحلة مفتوحة
  useEffect(() => {
    if (!navigator.geolocation) {
      setGps({ position: null, error: "المتصفح لا يدعم تحديد الموقع" });
      return;
    }
    const id = navigator.geolocation.watchPosition(
      (p) => {
        const position: Position = {
          latitude: p.coords.latitude, longitude: p.coords.longitude, accuracyMeters: Math.round(p.coords.accuracy),
          speedKmh: p.coords.speed != null ? Math.round(p.coords.speed * 3.6) : null, isMocked: false, recordedAtUtc: new Date().toISOString(),
        };
        setGps({ position, error: null });
        if (tripOpen && !demo) buffer.current.push(position);
      },
      (e) => setGps((g) => ({ ...g, error: e.code === e.PERMISSION_DENIED ? "اسمح للمتصفح بالوصول لموقعك" : "تعذر تحديد الموقع" })),
      { enableHighAccuracy: true, maximumAge: 10_000, timeout: 20_000 },
    );
    return () => navigator.geolocation.clearWatch(id);
  }, [tripOpen, demo]);

  // إرسال النقاط دفعات بتكرار السياسة
  useEffect(() => {
    if (!tripOpen) return;
    const interval = Math.max(15, d?.gpsIntervalSeconds ?? 60) * 1000;
    const t = setInterval(() => {
      const batch = buffer.current.splice(0);
      if (batch.length) void fieldApi.points(batch).catch(() => buffer.current.unshift(...batch));
    }, interval);
    return () => clearInterval(t);
  }, [tripOpen, d?.gpsIntervalSeconds]);

  const refresh = useCallback(() => void queryClient.invalidateQueries({ queryKey: ["field"] }), [queryClient]);

  const start = useAction({
    run: () => fieldApi.startTrip(gps.position),
    success: () => ["بدأت رحلة اليوم 🚗", "يُرسل موقعك الآن لمشرفك."],
    failure: "تعذر بدء الرحلة",
    onSuccess: () => { refresh(); },
  });

  const next = d?.plan.find((s) => s.state !== "Done");
  const done = d?.plan.filter((s) => s.state === "Done").length ?? 0;
  const customersById = useMemo(() => Object.fromEntries((d?.customers ?? []).map((c) => [c.id, c])), [d?.customers]);

  // فُتحت الشاشة لعميل بعينه (من «عملائي» أو لوحة المندوب): نفتح تسجيل الوصول له مباشرة إن أمكن، مرة واحدة
  const requested = params?.customerId ? customersById[params.customerId] : undefined;
  const handled = useRef<string | null>(null);
  useEffect(() => {
    if (!requested || handled.current === requested.id || !tripOpen || d?.openVisit) return;
    handled.current = requested.id;
    setCheckIn(requested);
  }, [requested, tripOpen, d?.openVisit]);

  if (day.isPending) return <div className="mx-auto max-w-xl space-y-3"><Skeleton className="h-48 !rounded-3xl" /><Skeleton className="h-64 !rounded-2xl" /></div>;
  if (!d) return <EmptyState title="تعذر تحميل يومك" description={day.error ? errorMessage(day.error) : undefined} />;

  const mapPoints = [
    ...d.plan.filter((s) => s.latitude != null).map((s) => ({
      id: s.customerId, lat: s.latitude!, lng: s.longitude!, label: String(s.sequence),
      color: s.state === "Done" ? "#16a34a" : s.state === "InProgress" ? "#2563eb" : "#94a3b8", title: s.customerName,
    })),
    ...(gps.position && !demo ? [{ id: "me", lat: gps.position.latitude, lng: gps.position.longitude, color: "#2563eb", avatar: "أنا", pulse: true, title: "موقعك" }] : []),
  ];

  return (
    <section className="mx-auto max-w-xl space-y-4">
      {/* ===== بطاقة الرحلة ===== */}
      <div className="hero-panel animate-in relative overflow-hidden rounded-3xl bg-gradient-to-bl from-header to-header-2 p-5 text-white shadow-pop">
        <div className="animate-float absolute -end-10 -top-10 size-40 rounded-full bg-[var(--sr-section-field)]/30 blur-2xl" aria-hidden />
        <div className="relative">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="whitespace-nowrap text-sm text-white/70">{new Date().toLocaleDateString(LOCALE, { weekday: "long", day: "numeric", month: "long" })}</p>
            <span className={`flex items-center gap-1.5 rounded-full px-2.5 py-1 text-xs font-bold ${gps.error ? "bg-danger-soft text-danger" : gps.position ? "bg-success-soft text-success" : "bg-white/10"}`}>
              <Satellite className="size-3.5" />{gps.error ?? (gps.position ? `GPS ± ${gps.position.accuracyMeters} م` : "يبحث عن الموقع…")}
            </span>
          </div>
          <h1 className="mt-2 text-2xl font-bold">{!d.trip ? "لم تبدأ رحلتك بعد" : tripOpen ? "رحلتك جارية" : "انتهت رحلة اليوم"}</h1>
          {d.trip && (
            <div className="mt-4 grid grid-cols-3 gap-2 text-center">
              <HeroStat label="الزيارات" value={`${done}/${d.plan.length || d.trip.visits}`} />
              <HeroStat label="المسافة" value={`${d.trip.distanceKm} كم`} />
              <HeroStat label="منذ" value={clock(d.trip.startedAtUtc)} />
            </div>
          )}
          <div className="mt-4">
            {d.trip?.status === "ClosingPending" ? (
              <button onClick={() => open({ key: "field.closing", screen: "field.closing", title: "الإغلاق اليومي" })}
                className="flex w-full items-center justify-center gap-2 rounded-2xl bg-warning-soft py-3 font-bold text-warning ring-1 ring-warning/40">
                ⏳ الإغلاق بانتظار المشرف — عرض التفاصيل
              </button>
            ) : !d.trip || !tripOpen ? (
              !d.trip && <button onClick={() => start.mutate()} disabled={start.isPending}
                className="flex w-full items-center justify-center gap-2 rounded-2xl bg-[var(--sr-section-field)] py-4 text-lg font-bold shadow-pop transition hover:brightness-110 disabled:opacity-60">
                <Play className="size-5" /> ابدأ رحلة اليوم
              </button>
            ) : (
              <div className="grid grid-cols-2 gap-2">
                <button onClick={() => setAddingExpense(true)}
                  className="flex items-center justify-center gap-2 rounded-2xl bg-white/10 py-3 font-bold ring-1 ring-white/20 transition hover:bg-white/20">
                  <ReceiptText className="size-4" /> مصروف
                </button>
                {/* الإقفال يمر بالإغلاق اليومي: مطابقة النقد الفعلي بالمتوقع (UC-19) */}
                <button onClick={() => open({ key: "field.closing", screen: "field.closing", title: "الإغلاق اليومي" })} disabled={!!d.openVisit}
                  className="flex items-center justify-center gap-2 rounded-2xl bg-white/10 py-3 font-bold ring-1 ring-white/20 transition hover:bg-white/20 disabled:opacity-40"
                  title={d.openVisit ? "انصرف من الزيارة المفتوحة أولاً (BR-10)" : undefined}>
                  <Square className="size-4" /> إغلاق اليوم
                </button>
              </div>
            )}
          </div>
        </div>
      </div>

      {DEMO && tripOpen && (
        <label className="flex items-center gap-2 rounded-xl bg-warning-soft px-3 py-2 text-xs text-warning">
          <input type="checkbox" checked={demo} onChange={(e) => setDemo(e.target.checked)} className="accent-[var(--sr-warning)]" />
          وضع العرض (بيئة التطوير فقط): يضع موقعك عند العميل ويُعلَّم «موقعاً محاكى» يراه المشرف.
        </label>
      )}

      {requested && (!tripOpen || (d.openVisit && d.openVisit.customerId !== requested.id)) && (
        <p className="rounded-xl bg-info-soft px-3 py-2.5 text-sm text-info">
          {!tripOpen ? `ابدأ رحلة اليوم أولاً، ثم سجّل وصولك عند «${requested.name}» لتبدأ البيع.` : `أنهِ زيارة «${d.openVisit!.customerName}» أولاً، ثم سجّل وصولك عند «${requested.name}».`}
        </p>
      )}

      {/* ===== الزيارة المفتوحة ===== */}
      {d.openVisit && (
        <div className="animate-scale-in rounded-2xl bg-success-soft p-4 ring-2 ring-success/40">
          <p className="flex items-center gap-2 text-xs font-bold text-success"><span className="animate-live size-2 rounded-full bg-success" /> في زيارة الآن</p>
          <p className="mt-1 text-lg font-bold">{d.openVisit.customerName}</p>
          <p className="text-xs text-muted">منذ {clock(d.openVisit.checkInAtUtc)} · {d.openVisit.withinGeofence ? `داخل النطاق (${Math.round(d.openVisit.distanceMeters)} م)` : "مسجلة استثناءً خارج النطاق"}</p>
          {/* أفعال الزيارة: البيع والتحصيل داخل الزيارة المفتوحة نفسها (BR-10) */}
          <div className="mt-3 grid grid-cols-2 gap-2">
            {can(user, Permissions.sales.invoiceCreate) && <Button icon={<ShoppingCart className="size-4" />} onClick={openPos}>فاتورة بيع</Button>}
            {can(user, Permissions.sales.collectionCreate) && <Button icon={<ReceiptText className="size-4" />} onClick={() => collect({ customerId: d.openVisit!.customerId, customerName: d.openVisit!.customerName })}>تحصيل</Button>}
          </div>
          <Button variant="primary" className="mt-2 w-full" icon={<LogOut className="size-4" />} onClick={() => setCheckingOut(true)}>تسجيل الانصراف</Button>
        </div>
      )}

      {/* ===== التالي ===== */}
      {tripOpen && !d.openVisit && next && customersById[next.customerId] && (
        <div className="animate-scale-in rounded-2xl bg-surface p-4 shadow-card ring-1 ring-line">
          <p className="text-xs font-bold text-primary">التالي في خطتك · رقم {next.sequence}{next.plannedTime && ` · ${next.plannedTime.slice(0, 5)}`}</p>
          <p className="mt-1 text-lg font-bold">{next.customerName}</p>
          {gps.position && next.latitude != null && <p className="text-xs text-muted">يبعد {Math.round(meters(gps.position, { latitude: next.latitude, longitude: next.longitude! }))} م عنك</p>}
          <div className="mt-3 grid grid-cols-2 gap-2">
            <Button variant="primary" icon={<LogIn className="size-4" />} onClick={() => setCheckIn(customersById[next.customerId]!)}>وصلت</Button>
            {next.latitude != null && <a className="inline-flex h-10 items-center justify-center gap-2 rounded-lg bg-surface text-sm font-semibold ring-1 ring-line hover:bg-surface-alt" target="_blank" rel="noreferrer"
              href={`https://www.openstreetmap.org/directions?to=${next.latitude},${next.longitude}`}><Navigation className="size-4" />الملاحة</a>}
          </div>
        </div>
      )}

      {/* ===== خطة اليوم ===== */}
      <Card padded={false}>
        <div className="flex items-center justify-between border-b border-line px-4 py-3">
          <p className="font-bold">خطة اليوم</p>
          {tripOpen && !d.openVisit && <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => setPicking(true)}>زيارة غير مخططة</Button>}
        </div>
        {d.plan.length === 0 && <p className="p-6 text-center text-sm text-faint">لا خطة منشورة لليوم. يمكنك زيارة عملائك كزيارات غير مخططة.</p>}
        <ol className="divide-y divide-line">
          {d.plan.map((s, i) => <StopRow key={s.customerId} stop={s} index={i} canVisit={tripOpen && !d.openVisit} onVisit={() => customersById[s.customerId] && setCheckIn(customersById[s.customerId]!)} visit={d.visits.find((v) => v.id === s.visitId)} />)}
        </ol>
      </Card>

      {mapPoints.length > 0 && <LazyMap height={300} points={mapPoints} route={false} />}

      <CheckInModal customer={checkIn} onClose={() => setCheckIn(null)} position={gps.position} demo={demo} onDone={refresh} />
      <ExpenseModal open={addingExpense} limit={expenseLimit.data?.autoApproveMax ?? 10_000} onClose={() => setAddingExpense(false)} />
      <CheckOutModal open={checkingOut} visitId={d.openVisit?.id ?? null} onClose={() => setCheckingOut(false)} onDone={refresh} />
      <Modal open={picking} onClose={() => setPicking(false)} title="زيارة غير مخططة">
        <ul className="max-h-96 divide-y divide-line overflow-auto">
          {d.customers.map((c) => (
            <li key={c.id}>
              <button onClick={() => { setPicking(false); setCheckIn(c); }} className="flex w-full items-center gap-3 px-2 py-2.5 text-start hover:bg-surface-alt">
                <MapPin className="size-4 text-faint" />
                <span className="flex-1 text-sm font-medium">{c.name}</span>
                {gps.position && c.latitude != null && <span className="text-xs text-muted">{Math.round(meters(gps.position, { latitude: c.latitude, longitude: c.longitude! }))} م</span>}
              </button>
            </li>
          ))}
        </ul>
      </Modal>
    </section>
  );
}

function HeroStat({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-xl bg-white/10 px-2 py-2 ring-1 ring-white/10">
      <p className="text-[11px] text-white/60">{label}</p>
      <p className="font-bold tabular-nums">{value}</p>
    </div>
  );
}

function StopRow({ stop, index, canVisit, onVisit, visit }: { stop: StopView; index: number; canVisit: boolean; onVisit: () => void; visit?: { durationMinutes: number | null; withinGeofence: boolean; outcome: VisitOutcome | null } }) {
  const tone = stop.state === "Done" ? "bg-success text-white" : stop.state === "InProgress" ? "bg-primary text-primary-fg animate-pop" : "bg-surface-alt text-muted";
  return (
    <li style={stagger(index)} className="stagger flex items-center gap-3 px-4 py-3">
      <span className={`grid size-8 shrink-0 place-items-center rounded-full text-xs font-bold ${tone}`}>{stop.state === "Done" ? <CheckCircle2 className="size-4" /> : stop.sequence}</span>
      <div className="min-w-0 flex-1">
        <p className={`truncate text-sm font-semibold ${stop.state === "Done" ? "text-muted line-through decoration-faint" : ""}`}>{stop.customerName}</p>
        <p className="flex items-center gap-2 text-[11px] text-faint">
          {stop.plannedTime && <span className="flex items-center gap-1" dir="ltr"><Clock className="size-3" />{stop.plannedTime.slice(0, 5)}</span>}
          {visit?.outcome && <span style={{ color: outcomeInfo[visit.outcome].color }}>{outcomeInfo[visit.outcome].label} · {minutesText(visit.durationMinutes)}</span>}
          {visit && !visit.withinGeofence && <span className="text-danger">خارج النطاق</span>}
        </p>
      </div>
      {stop.state === "Pending" && canVisit && <Button size="sm" icon={<LogIn className="size-3.5" />} onClick={onVisit}>وصلت</Button>}
    </li>
  );
}

function CheckInModal({ customer, onClose, position, demo, onDone }: { customer: FieldCustomer | null; onClose: () => void; position: Position | null; demo: boolean; onDone: () => void }) {
  const [reason, setReason] = useState("");
  useEffect(() => setReason(""), [customer]);

  // في وضع العرض: موقع داخل نطاق العميل، معلَّم «محاكى» بأمانة
  const at: Position | null = customer && demo && customer.latitude != null
    ? { latitude: customer.latitude + 0.0002, longitude: customer.longitude!, accuracyMeters: 8, isMocked: true }
    : position;
  const distance = customer?.latitude != null && at ? Math.round(meters(at, { latitude: customer.latitude, longitude: customer.longitude! })) : null;
  const outside = distance != null && customer ? distance > customer.geofenceMeters + Math.min(at?.accuracyMeters ?? 0, 100) : false;
  const needsReason = outside || !!at?.isMocked;

  const save = useAction({
    run: () => fieldApi.checkIn(customer!.id, at!, needsReason ? reason || (demo ? "وضع العرض التجريبي" : "") : null),
    success: () => [`وصلت إلى ${customer!.name}`, outside ? "سُجلت استثناءً خارج النطاق وأُبلغ المشرف." : "تحقق النظام من وجودك داخل نطاق المحل ✓"],
    failure: "تعذر تسجيل الوصول",
    onSuccess: () => {
      onDone();
      onClose();
    },
  });

  return (
    <FormModal open={!!customer} onClose={onClose} title={`الوصول إلى ${customer?.name ?? ""}`} submitLabel="تأكيد الوصول"
      submitIcon={<LogIn className="size-4" />} submitting={save.isPending} canSubmit={!(!at || (needsReason && !reason.trim() && !demo))} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        {!at && <p className="flex items-center gap-2 rounded-xl bg-warning-soft p-3 text-sm text-warning"><Crosshair className="size-4" />بانتظار تحديد موقعك…</p>}
        {distance != null && (
          <div className={`flex items-center gap-3 rounded-xl p-4 ${outside ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>
            {outside ? <TriangleAlert className="size-6" /> : <ShieldCheck className="size-6" />}
            <div>
              <p className="font-bold">{outside ? "أنت خارج النطاق الجغرافي للعميل" : "أنت داخل نطاق المحل"}</p>
              <p className="text-sm">تبعد {distance} م · النطاق المسموح {customer?.geofenceMeters} م</p>
            </div>
          </div>
        )}
        {needsReason && (
          <Field label="سبب الاستثناء" required hint="الزيارة لا تُرفض، بل تُسجَّل استثناءً بسببك ويراها المشرف (BR-11)">
            <TextArea value={reason} onChange={(e) => setReason(e.target.value)} placeholder={demo ? "وضع العرض التجريبي" : "مثل: المحل داخل سوق، أو موقع العميل في النظام غير دقيق"} />
          </Field>
        )}
      </div>
    </FormModal>
  );
}

function CheckOutModal({ open, visitId, onClose, onDone }: { open: boolean; visitId: string | null; onClose: () => void; onDone: () => void }) {
  const [outcome, setOutcome] = useState<VisitOutcome>("Sale");
  const [notes, setNotes] = useState("");
  const save = useAction({
    run: () => fieldApi.checkOut(visitId!, outcome, notes || null),
    success: "سُجل الانصراف",
    failure: "تعذر تسجيل الانصراف",
    onSuccess: () => {
      onDone();
      onClose();
      setNotes("");
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title="نتيجة الزيارة" submitLabel="انصراف"
      submitIcon={<Flag className="size-4" />} submitting={save.isPending} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-2">
          {(Object.keys(outcomeInfo) as VisitOutcome[]).map((o) => (
            <button key={o} type="button" onClick={() => setOutcome(o)}
              className={`rounded-xl py-3 text-sm font-semibold ring-1 transition ${outcome === o ? "text-white ring-transparent" : "ring-line hover:bg-surface-alt"}`}
              style={outcome === o ? { background: outcomeInfo[o].color } : undefined}>{outcomeInfo[o].label}</button>
          ))}
        </div>
        <Field label="ملاحظات"><SelectInput value="" onChange={(e) => e.target.value && setNotes(e.target.value)} placeholder="ملاحظة سريعة…"
          options={["العميل طلب زيارة الأسبوع القادم", "المخزون عنده كافٍ", "يطلب عرض سعر", "شكوى من منتج"].map((x) => ({ value: x, label: x }))} /></Field>
        <TextArea value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="أو اكتب ملاحظتك" />
      </div>
    </FormModal>
  );
}
