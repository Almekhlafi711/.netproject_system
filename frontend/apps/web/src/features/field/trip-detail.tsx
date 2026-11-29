import { useEffect, useMemo, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Clock, LogIn, MapPin, Pause, Play, Route, ShieldCheck, Target, Timer, TriangleAlert } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge } from "../../components/ui/fields";
import { Skeleton, stagger } from "../../components/ui/motion";
import { LazyMap } from "../../components/map/lazy-map";
import { initials } from "../messages/messages-api";
import { alertInfo, clock, fieldApi, minutesText, outcomeInfo } from "./field-api";

/**
 * تفاصيل الرحلة (FR-21): المسار الكامل من نقاط التتبع، والزيارات بنتيجة التحقق الجغرافي، والخطة، والتنبيهات.
 * «إعادة التشغيل» تحرّك المندوب على مساره الفعلي بشريط زمني، كما في أنظمة التتبع العالمية،
 * فيرى المشرف أين كان المندوب في أي لحظة من اليوم.
 */
export function TripDetailScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const detail = useQuery({ queryKey: ["field", "trip", id], queryFn: () => fieldApi.trip(id), enabled: !!id });
  const [cursor, setCursor] = useState(0);
  const [playing, setPlaying] = useState(false);
  const timer = useRef<ReturnType<typeof setInterval>>(undefined);
  const path = useMemo(() => detail.data?.path ?? [], [detail.data]);

  useEffect(() => setCursor(Math.max(0, path.length - 1)), [path.length]);
  useEffect(() => {
    if (!playing) return;
    timer.current = setInterval(() => setCursor((c) => {
      if (c >= path.length - 1) {
        setPlaying(false);
        return c;
      }
      return Math.min(path.length - 1, c + Math.max(1, Math.round(path.length / 300)));
    }), 60);
    return () => clearInterval(timer.current);
  }, [playing, path.length]);

  if (detail.isPending) return <div className="space-y-4"><Skeleton className="h-28 !rounded-2xl" /><Skeleton className="h-[520px] !rounded-xl" /></div>;
  if (!detail.data) return <EmptyState title="الرحلة غير موجودة أو خارج نطاقك" description={detail.error ? errorMessage(detail.error) : undefined} />;

  const { trip, visits, plan, alerts } = detail.data;
  const now = path[cursor];
  const nowTime = now ? new Date(now.atUtc).getTime() : Date.now();
  const visibleVisits = visits.filter((v) => new Date(v.checkInAtUtc).getTime() <= nowTime);

  const points = [
    ...plan.filter((s) => s.state === "Pending" && s.latitude != null).map((s) => ({
      id: `p-${s.customerId}`, lat: s.latitude!, lng: s.longitude!, color: "#94a3b8", label: String(s.sequence), muted: true, title: s.customerName, subtitle: "مخطط ولم يُزر",
    })),
    ...visibleVisits.map((v, i) => ({
      id: v.id, lat: v.latitude, lng: v.longitude, color: v.withinGeofence ? "#16a34a" : "#dc2626", label: String(i + 1),
      title: v.customerName, subtitle: `${clock(v.checkInAtUtc)} · ${minutesText(v.durationMinutes)}`, radius: v.withinGeofence ? undefined : v.geofenceMeters,
    })),
    ...(now ? [{ id: "rep", lat: now.lat, lng: now.lng, color: "#2563eb", avatar: initials(trip.repName), pulse: playing, title: trip.repName, subtitle: clock(now.atUtc) }] : []),
  ];
  const paths = [
    { id: "done", color: "#2563eb", points: path.slice(0, cursor + 1).map((p) => [p.lat, p.lng] as [number, number]), weight: 5 },
    { id: "rest", color: "#94a3b8", points: path.slice(cursor).map((p) => [p.lat, p.lng] as [number, number]), weight: 3, dashed: true },
  ];

  return (
    <section className="space-y-4">
      <div className="animate-in flex flex-wrap items-center justify-between gap-4 rounded-2xl bg-surface p-5 shadow-card ring-1 ring-line">
        <div className="flex items-center gap-3">
          <span className="grid size-12 place-items-center rounded-full bg-primary text-sm font-bold text-primary-fg">{initials(trip.repName)}</span>
          <div>
            <h1 className="flex items-center gap-2 text-xl font-bold">رحلة {trip.repName} {trip.status === "Open" ? <Badge tone="green" dot>مفتوحة</Badge> : <Badge tone="slate" dot>مقفلة</Badge>}</h1>
            <p className="text-sm text-muted">{trip.date} · من {clock(trip.startedAtUtc)} إلى {trip.closedAtUtc ? clock(trip.closedAtUtc) : "الآن"}</p>
          </div>
        </div>
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
          <Stat icon={<Route className="size-4" />} label="المسافة" value={`${trip.distanceKm} كم`} />
          <Stat icon={<Target className="size-4" />} label="الالتزام بالخطة" value={trip.adherencePercent != null ? `${trip.adherencePercent}%` : "—"} />
          <Stat icon={<LogIn className="size-4" />} label="الزيارات" value={`${trip.visits} (${trip.plannedVisited}/${trip.plannedStops})`} />
          <Stat icon={<Timer className="size-4" />} label="زمن الزيارات" value={minutesText(trip.visitMinutes)} />
          <Stat icon={<AlertTriangle className="size-4" />} label="استثناءات" value={trip.exceptions} danger={trip.exceptions > 0} />
        </div>
      </div>

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[minmax(0,1fr)_380px]">
        <Card padded={false} className="overflow-hidden">
          <LazyMap height={540} points={points} paths={paths} fit="once" />
          {/* شريط إعادة التشغيل */}
          <div className="flex items-center gap-3 border-t border-line px-4 py-3">
            <Button size="sm" variant="primary" icon={playing ? <Pause className="size-4" /> : <Play className="size-4" />} disabled={path.length < 2}
              onClick={() => { if (cursor >= path.length - 1) setCursor(0); setPlaying((p) => !p); }}>
              {playing ? "إيقاف" : "إعادة تشغيل"}
            </Button>
            <input type="range" min={0} max={Math.max(0, path.length - 1)} value={cursor} onChange={(e) => { setPlaying(false); setCursor(Number(e.target.value)); }}
              className="flex-1 accent-[var(--sr-primary)]" aria-label="الزمن" dir="ltr" />
            <span className="w-28 text-end text-sm font-bold tabular-nums">{now ? clock(now.atUtc) : "—"}</span>
            <span className="text-xs text-muted">{now?.speedKmh != null ? `${Math.round(now.speedKmh)} كم/س` : ""}</span>
          </div>
        </Card>

        <Card padded={false} className="flex max-h-[600px] flex-col">
          <p className="border-b border-line px-4 py-3 font-bold">الخط الزمني</p>
          <ol className="flex-1 space-y-2 overflow-auto p-3">
            {visits.length === 0 && <li className="p-6 text-center text-sm text-faint">لا زيارات في هذه الرحلة</li>}
            {visits.map((v, i) => {
              const passed = new Date(v.checkInAtUtc).getTime() <= nowTime;
              return (
                <li key={v.id} style={stagger(i)} className={`stagger relative flex gap-3 rounded-xl p-3 ring-1 transition ${passed ? "ring-line" : "opacity-45 ring-line"}`}>
                  <span className={`grid size-8 shrink-0 place-items-center rounded-full text-xs font-bold text-white ${v.withinGeofence ? "bg-success" : "bg-danger"}`}>{i + 1}</span>
                  <div className="min-w-0 flex-1">
                    <div className="flex items-center justify-between gap-2">
                      <p className="truncate text-sm font-bold">{v.customerName}</p>
                      {v.outcome && <span className="rounded-full px-2 py-0.5 text-[10px] font-bold text-white" style={{ background: outcomeInfo[v.outcome].color }}>{outcomeInfo[v.outcome].label}</span>}
                    </div>
                    <p className="flex flex-wrap items-center gap-x-2 text-[11px] text-muted">
                      <span className="flex items-center gap-1"><Clock className="size-3" />{clock(v.checkInAtUtc)} – {v.checkOutAtUtc ? clock(v.checkOutAtUtc) : "الآن"}</span>
                      <span>{minutesText(v.durationMinutes)}</span>
                      {!v.planned && <Badge tone="violet">غير مخططة</Badge>}
                    </p>
                    {v.withinGeofence
                      ? <p className="mt-1 flex items-center gap-1 text-[11px] text-success"><ShieldCheck className="size-3" />داخل النطاق ({Math.round(v.distanceMeters)} م)</p>
                      : <p className="mt-1 rounded-lg bg-danger-soft px-2 py-1 text-[11px] text-danger"><TriangleAlert className="me-1 inline size-3" />خارج النطاق بـ {Math.round(v.distanceMeters)} م — «{v.exceptionReason}»</p>}
                  </div>
                </li>
              );
            })}
            {plan.filter((s) => s.state === "Pending").map((s) => (
              <li key={s.customerId} className="flex items-center gap-3 rounded-xl border border-dashed border-line p-3 text-sm text-muted">
                <MapPin className="size-4" /> {s.customerName} <span className="ms-auto text-xs">لم يُزر</span>
              </li>
            ))}
          </ol>
          {alerts.length > 0 && (
            <div className="border-t border-line p-3">
              <p className="mb-2 text-xs font-bold text-muted">تنبيهات الرحلة</p>
              <div className="flex flex-wrap gap-1.5">{alerts.map((a) => <Badge key={a.id} tone={alertInfo[a.type]?.tone ?? "amber"}>{alertInfo[a.type]?.label ?? a.type} · {clock(a.occurredAtUtc)}</Badge>)}</div>
            </div>
          )}
        </Card>
      </div>
    </section>
  );
}

function Stat({ icon, label, value, danger }: { icon: React.ReactNode; label: string; value: string | number; danger?: boolean }) {
  return (
    <div className="rounded-xl bg-surface-alt px-3 py-2">
      <p className="flex items-center gap-1 text-[11px] text-muted">{icon}{label}</p>
      <p className={`text-base font-bold tabular-nums ${danger ? "text-danger" : ""}`}>{value}</p>
    </div>
  );
}
