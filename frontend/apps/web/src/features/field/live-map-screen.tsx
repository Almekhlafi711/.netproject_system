import { useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { BellRing, CheckCheck, CircleDot, Footprints, LogIn, LogOut, MapPinned, Navigation, Radio, Route, Search, ShieldAlert, Timer, Users, X } from "lucide-react";
import { Button } from "../../components/ui/button";
import { Badge } from "../../components/ui/fields";
import { Skeleton, stagger } from "../../components/ui/motion";
import { LazyMap, type MapPath, type MapPoint } from "../../components/map/lazy-map";
import { useWorkspace } from "../../workspace/workspace";
import { initials } from "../messages/messages-api";
import { ago, alertInfo, clock, fieldApi, stateInfo, type RepLive } from "./field-api";
import { useTracking } from "./use-tracking";

const repColors = ["#2563eb", "#16a34a", "#9333ea", "#ea580c", "#0891b2", "#db2777", "#ca8a04", "#4f46e5"];

/** فتح تفاصيل رحلة في تبويب مستقل (إعادة تشغيل اليوم). */
export function useOpenTrip() {
  const { open } = useWorkspace();
  return (t: { id: string; title: string }) => open({ key: `field.trip:${t.id}`, screen: "field.trip", title: t.title, params: { id: t.id } });
}

/**
 * الخريطة اللحظية للفريق (FR-22) على طريقة أنظمة تتبع المناديب العالمية:
 * قائمة المناديب بحالتهم وتقدمهم في خطة اليوم ← الخريطة بمواقعهم الحية وآثار حركتهم ← شريط النشاط والتنبيهات.
 * كل شيء يتحدث لحظياً عبر SignalR دون إعادة تحميل.
 */
export function LiveMapScreen() {
  const queryClient = useQueryClient();
  const openTrip = useOpenTrip();
  const live = useQuery({ queryKey: ["field", "live"], queryFn: fieldApi.live, refetchInterval: 120_000 });
  const { status, trails, flash } = useTracking(true);
  const [selected, setSelected] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [panel, setPanel] = useState<"activity" | "alerts">("activity");

  const data = live.data;
  const reps = useMemo(() => data?.reps ?? [], [data]);
  const colorOf = useMemo(() => Object.fromEntries(reps.map((r, i) => [r.repId, repColors[i % repColors.length]!])), [reps]);
  const selectedRep = reps.find((r) => r.repId === selected) ?? null;

  // مسار الرحلة الكامل للمندوب المختار مع زياراته
  const detail = useQuery({
    queryKey: ["field", "trip", selectedRep?.tripId, selectedRep?.visitsDone],
    queryFn: () => fieldApi.trip(selectedRep!.tripId!),
    enabled: !!selectedRep?.tripId,
  });

  const acknowledge = useAction({
    run: (id: string) => fieldApi.acknowledge(id),
    failure: "تعذر التنفيذ",
    onSuccess: (_, id) => { queryClient.setQueryData<typeof data>(["field", "live"], (l) => l && ({ ...l, openAlerts: Math.max(0, l.openAlerts - 1), alerts: l.alerts.filter((a) => a.id !== id) })); },
  });

  const points: MapPoint[] = useMemo(() => {
    const repPoints = reps.filter((r) => r.latitude != null && r.longitude != null).map((r) => ({
      id: r.repId, lat: r.latitude!, lng: r.longitude!, color: stateInfo[r.state].color, avatar: initials(r.name),
      pulse: r.state === "Moving" || r.state === "InVisit",
      title: r.name, subtitle: `${stateInfo[r.state].label}${r.currentCustomer ? ` · ${r.currentCustomer}` : ""} · ${ago(r.lastAtUtc)}`,
    }));
    const visitPoints = (detail.data?.visits ?? []).map((v, i) => ({
      id: `v-${v.id}`, lat: v.latitude, lng: v.longitude, color: v.withinGeofence ? "#16a34a" : "#dc2626", label: String(i + 1),
      title: v.customerName, subtitle: `${clock(v.checkInAtUtc)} · ${v.withinGeofence ? "داخل النطاق" : `خارج النطاق ${Math.round(v.distanceMeters)} م`}`,
    }));
    const pending = (detail.data?.plan ?? []).filter((s) => s.state === "Pending" && s.latitude != null).map((s) => ({
      id: `p-${s.customerId}`, lat: s.latitude!, lng: s.longitude!, color: "#94a3b8", label: String(s.sequence), muted: true,
      title: s.customerName, subtitle: `مخطط${s.plannedTime ? ` ${s.plannedTime.slice(0, 5)}` : ""} · لم يُزر بعد`,
    }));
    return [...pending, ...visitPoints, ...repPoints];
  }, [reps, detail.data]);

  const paths: MapPath[] = useMemo(() => {
    const live = Object.entries(trails).map(([id, pts]) => ({ id, color: colorOf[id] ?? "#2563eb", points: pts, weight: 3 }));
    const full = detail.data ? [{ id: "full", color: colorOf[detail.data.trip.repId] ?? "#2563eb", points: detail.data.path.map((p) => [p.lat, p.lng] as [number, number]), weight: 5 }] : [];
    return [...full, ...live];
  }, [trails, detail.data, colorOf]);

  const filtered = reps.filter((r) => !search.trim() || r.name.includes(search.trim()));
  const focus = selectedRep?.latitude != null ? { lat: selectedRep.latitude, lng: selectedRep.longitude!, zoom: 14 } : null;

  if (live.isPending) return <div className="space-y-3"><Skeleton className="h-16 !rounded-xl" /><Skeleton className="h-[640px] !rounded-xl" /></div>;

  return (
    <section className="flex h-[calc(100vh-11.5rem)] min-h-[620px] flex-col gap-3">
      {/* ===== الشريط العلوي: الحالة والمؤشرات ===== */}
      <header className="flex flex-wrap items-center gap-3">
        <div className="me-auto flex items-center gap-3">
          <span className="grid size-11 place-items-center rounded-xl bg-[var(--sr-section-field)]/10 text-[var(--sr-section-field)]"><MapPinned className="size-5" /></span>
          <div>
            <h1 className="flex items-center gap-2 text-xl font-bold">
              الخريطة اللحظية
              <span className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-bold ${status === "live" ? "bg-success-soft text-success" : status === "connecting" ? "bg-warning-soft text-warning" : "bg-danger-soft text-danger"}`}>
                <span className={`size-2 rounded-full ${status === "live" ? "animate-live bg-success" : status === "connecting" ? "animate-pulse bg-warning" : "bg-danger"}`} />
                {status === "live" ? "مباشر" : status === "connecting" ? "يتصل…" : "غير متصل"}
              </span>
            </h1>
            <p className="text-xs text-muted">مواقع الفريق وتقدمهم في خطة اليوم · {data?.date}</p>
          </div>
        </div>
        <Kpi icon={<Users className="size-4" />} label="نشطون الآن" value={`${data?.activeReps ?? 0}/${reps.length}`} />
        <Kpi icon={<CircleDot className="size-4" />} label="في زيارة" value={data?.inVisit ?? 0} tone="text-success" />
        <Kpi icon={<CheckCheck className="size-4" />} label="الزيارات" value={`${data?.visitsDone ?? 0}/${data?.planned ?? 0}`} />
        <Kpi icon={<Route className="size-4" />} label="كم اليوم" value={data?.distanceKm ?? 0} />
        <Kpi icon={<ShieldAlert className="size-4" />} label="استثناءات" value={data?.exceptions ?? 0} tone={data?.exceptions ? "text-danger" : undefined} />
      </header>

      <div className="grid grid-cols-1 min-h-0 flex-1 gap-3 xl:grid-cols-[300px_minmax(0,1fr)_300px]">
        {/* ===== المناديب ===== */}
        <aside className="flex min-h-0 flex-col overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line">
          <div className="border-b border-line p-3">
            <div className="relative">
              <Search className="pointer-events-none absolute start-2.5 top-1/2 size-4 -translate-y-1/2 text-faint" />
              <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="بحث عن مندوب…" className="w-full rounded-lg bg-surface-alt py-2 pe-2 ps-8 text-sm outline-none focus:ring-2 focus:ring-primary/20" />
            </div>
          </div>
          <ul className="min-h-0 flex-1 space-y-1.5 overflow-auto p-2">
            {filtered.map((r, i) => (
              <RepCard key={r.repId} rep={r} index={i} color={colorOf[r.repId]!} selected={selected === r.repId} flash={flash === r.repId}
                onSelect={() => setSelected(selected === r.repId ? null : r.repId)}
                onOpen={() => r.tripId && openTrip({ id: r.tripId, title: `رحلة ${r.name}` })} />
            ))}
          </ul>
          <div className="flex flex-wrap gap-x-3 gap-y-1 border-t border-line p-3 text-[11px] text-muted">
            {Object.entries(stateInfo).map(([k, v]) => <span key={k} className="flex items-center gap-1"><span className="size-2 rounded-full" style={{ background: v.color }} />{v.label}</span>)}
          </div>
        </aside>

        {/* ===== الخريطة ===== */}
        <div className="relative min-h-[420px]">
          <LazyMap height="100%" points={points} paths={paths} fit="once" focus={focus} selectedId={selected}
            onSelect={(id) => reps.some((r) => r.repId === id) && setSelected(id)} />
          {selectedRep && (
            <div className="animate-scale-in absolute bottom-3 start-3 z-[500] w-80 rounded-xl bg-surface/95 p-4 shadow-pop ring-1 ring-line backdrop-blur">
              <div className="flex items-start justify-between gap-2">
                <div className="flex items-center gap-2">
                  <span className="grid size-10 place-items-center rounded-full text-sm font-bold text-white" style={{ background: colorOf[selectedRep.repId] }}>{initials(selectedRep.name)}</span>
                  <div>
                    <p className="font-bold">{selectedRep.name}</p>
                    <Badge tone={stateInfo[selectedRep.state].tone} dot>{stateInfo[selectedRep.state].label}</Badge>
                  </div>
                </div>
                <button onClick={() => setSelected(null)} className="rounded p-1 text-faint hover:text-fg" aria-label="إغلاق"><X className="size-4" /></button>
              </div>
              <dl className="mt-3 grid grid-cols-3 gap-2 text-center text-xs">
                <div className="rounded-lg bg-surface-alt p-2"><dt className="text-muted">الزيارات</dt><dd className="font-bold">{selectedRep.visitsDone}/{selectedRep.planned}</dd></div>
                <div className="rounded-lg bg-surface-alt p-2"><dt className="text-muted">المسافة</dt><dd className="font-bold">{selectedRep.distanceKm} كم</dd></div>
                <div className="rounded-lg bg-surface-alt p-2"><dt className="text-muted">آخر إشارة</dt><dd className="font-bold">{ago(selectedRep.lastAtUtc)}</dd></div>
              </dl>
              {selectedRep.currentCustomer && <p className="mt-2 rounded-lg bg-success-soft px-3 py-1.5 text-xs font-semibold text-success">في زيارة: {selectedRep.currentCustomer}</p>}
              {selectedRep.tripId && <Button size="sm" className="mt-3 w-full" icon={<Footprints className="size-3.5" />} onClick={() => openTrip({ id: selectedRep.tripId!, title: `رحلة ${selectedRep.name}` })}>تفاصيل الرحلة وإعادة تشغيلها</Button>}
            </div>
          )}
        </div>

        {/* ===== النشاط والتنبيهات ===== */}
        <aside className="flex min-h-0 flex-col overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line">
          <div role="tablist" className="flex border-b border-line">
            {([["activity", "النشاط", Radio], ["alerts", "التنبيهات", BellRing]] as const).map(([k, label, Icon]) => (
              <button key={k} role="tab" aria-selected={panel === k} onClick={() => setPanel(k)}
                className={`-mb-px flex flex-1 items-center justify-center gap-1.5 border-b-2 py-3 text-sm transition ${panel === k ? "border-primary font-bold text-primary" : "border-transparent text-muted"}`}>
                <Icon className="size-4" />{label}
                {k === "alerts" && !!data?.openAlerts && <span key={data.openAlerts} className="animate-pop rounded-full bg-danger px-1.5 text-[10px] font-bold text-white">{data.openAlerts}</span>}
              </button>
            ))}
          </div>
          <ul className="min-h-0 flex-1 divide-y divide-line overflow-auto">
            {panel === "activity" && data?.activity.map((a, i) => (
              <li key={`${a.repId}-${a.atUtc}-${a.kind}`} className={`flex gap-3 px-3 py-2.5 ${i === 0 ? "animate-scale-in" : ""}`}>
                <ActivityIcon kind={a.kind} ok={a.withinGeofence} />
                <div className="min-w-0 flex-1 text-sm">
                  <p className="truncate"><b>{a.repName}</b> {activityText(a.kind)}{a.customerName && <> <span className="text-primary">{a.customerName}</span></>}</p>
                  <p className="text-[11px] text-faint">{clock(a.atUtc)}{a.withinGeofence === false && <span className="ms-1 font-semibold text-danger">· خارج النطاق</span>}</p>
                </div>
              </li>
            ))}
            {panel === "activity" && !data?.activity.length && <li className="p-6 text-center text-sm text-faint">لا نشاط بعد اليوم</li>}
            {panel === "alerts" && data?.alerts.map((a) => (
              <li key={a.id} className="animate-in space-y-1.5 px-3 py-2.5">
                <div className="flex items-center justify-between gap-2">
                  <Badge tone={alertInfo[a.type]?.tone ?? "amber"}>{alertInfo[a.type]?.label ?? a.type}</Badge>
                  <span className="text-[11px] text-faint">{ago(a.occurredAtUtc)}</span>
                </div>
                <p className="text-sm"><b>{a.repName}:</b> {a.message}</p>
                <button onClick={() => acknowledge.mutate(a.id)} className="text-xs font-semibold text-primary hover:underline">تم الاطلاع</button>
              </li>
            ))}
            {panel === "alerts" && !data?.alerts.length && <li className="p-6 text-center text-sm text-faint">لا تنبيهات مفتوحة 👌</li>}
          </ul>
        </aside>
      </div>
    </section>
  );
}

function Kpi({ icon, label, value, tone }: { icon: React.ReactNode; label: string; value: string | number; tone?: string }) {
  return (
    <div className="flex items-center gap-2 rounded-xl bg-surface px-3 py-2 shadow-card ring-1 ring-line">
      <span className="text-muted">{icon}</span>
      <div className="leading-tight">
        <p className="text-[11px] text-muted">{label}</p>
        <p className={`text-base font-bold tabular-nums ${tone ?? ""}`}>{value}</p>
      </div>
    </div>
  );
}

function RepCard({ rep, index, color, selected, flash, onSelect, onOpen }: { rep: RepLive; index: number; color: string; selected: boolean; flash: boolean; onSelect: () => void; onOpen: () => void }) {
  const state = stateInfo[rep.state];
  const progress = rep.planned ? Math.min(100, Math.round((rep.visitsDone / rep.planned) * 100)) : 0;
  return (
    <li style={stagger(index)} className="stagger">
      <button onClick={onSelect} onDoubleClick={onOpen}
        className={`w-full rounded-xl p-3 text-start ring-1 transition ${selected ? "bg-primary-soft ring-2 ring-primary" : "ring-line hover:bg-surface-alt"} ${flash ? "animate-pop" : ""}`}>
        <div className="flex items-center gap-3">
          <span className="relative">
            <span className="grid size-10 place-items-center rounded-full text-xs font-bold text-white" style={{ background: color }}>{initials(rep.name)}</span>
            <span className={`absolute -bottom-0.5 -end-0.5 size-3.5 rounded-full ring-2 ring-surface ${rep.state === "Moving" || rep.state === "InVisit" ? "animate-live" : ""}`} style={{ background: state.color }} />
          </span>
          <span className="min-w-0 flex-1">
            <span className="flex items-center justify-between gap-1">
              <b className="truncate text-sm">{rep.name}</b>
              {rep.openAlerts > 0 && <span className="rounded-full bg-danger px-1.5 text-[10px] font-bold text-white">{rep.openAlerts}</span>}
            </span>
            <span className="block truncate text-[11px]" style={{ color: state.color }}>
              {state.label}{rep.currentCustomer ? ` · ${rep.currentCustomer}` : ""}{rep.lastAtUtc && rep.state !== "NotStarted" ? ` · ${ago(rep.lastAtUtc)}` : ""}
            </span>
          </span>
        </div>
        <div className="mt-2.5 flex items-center gap-2 text-[11px] text-muted">
          <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt">
            <span className="block h-full rounded-full transition-[width] duration-700" style={{ width: `${progress}%`, background: color }} />
          </span>
          <span className="tabular-nums">{rep.visitsDone}/{rep.planned}</span>
          <span className="flex items-center gap-0.5 tabular-nums"><Navigation className="size-3" />{rep.distanceKm}</span>
          {rep.startedAtUtc && <span className="flex items-center gap-0.5"><Timer className="size-3" />{clock(rep.startedAtUtc)}</span>}
        </div>
      </button>
    </li>
  );
}

function activityText(kind: string) {
  return kind === "TripStarted" ? "بدأ رحلته" : kind === "TripClosed" ? "أقفل رحلته" : kind === "CheckIn" ? "وصل إلى" : "انصرف من";
}

function ActivityIcon({ kind, ok }: { kind: string; ok: boolean | null }) {
  const map = {
    TripStarted: { icon: <Navigation className="size-4" />, cls: "bg-info-soft text-info" },
    TripClosed: { icon: <CheckCheck className="size-4" />, cls: "bg-violet-500/10 text-violet-500" },
    CheckIn: { icon: <LogIn className="size-4" />, cls: ok === false ? "bg-danger-soft text-danger" : "bg-success-soft text-success" },
    CheckOut: { icon: <LogOut className="size-4" />, cls: "bg-surface-alt text-muted" },
  } as const;
  const m = map[kind as keyof typeof map] ?? map.CheckOut;
  return <span className={`grid size-8 shrink-0 place-items-center rounded-full ${m.cls}`}>{m.icon}</span>;
}

