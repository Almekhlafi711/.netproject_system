import { useEffect, useRef, useState } from "react";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { useQueryClient } from "@tanstack/react-query";
import { getAccessToken } from "../../lib/api";
import { playChime } from "../../lib/realtime";
import { toast } from "../../components/ui/toast";
import type { Activity, Alert, LivePosition, TeamLive } from "./field-api";

export type Trails = Record<string, [number, number][]>;

/**
 * الاتصال اللحظي بخريطة الفريق (/hubs/tracking): مواقع المناديب وأحداثهم وتنبيهاتهم.
 * يعمل فقط والشاشة مفتوحة، ويحدّث ذاكرة React Query مباشرة فتتحرك النقاط دون إعادة تحميل.
 * يحتفظ بأثر الحركة لكل مندوب خلال الجلسة (الخطوط خلف الصور الرمزية).
 */
export function useTracking(enabled: boolean) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<"connecting" | "live" | "offline">("connecting");
  const [trails, setTrails] = useState<Trails>({});
  const [flash, setFlash] = useState<string | null>(null);
  const flashTimer = useRef<ReturnType<typeof setTimeout>>(undefined);

  useEffect(() => {
    if (!enabled) return;
    const conn = new HubConnectionBuilder()
      .withUrl("/hubs/tracking", { accessTokenFactory: () => getAccessToken() ?? "" })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build();

    const patch = (fn: (live: TeamLive) => TeamLive) => queryClient.setQueryData<TeamLive>(["field", "live"], (live) => (live ? fn(live) : live));

    conn.on("Position", (p: LivePosition) => {
      patch((live) => ({
        ...live,
        reps: live.reps.map((r) => (r.repId === p.repId
          ? { ...r, latitude: p.latitude, longitude: p.longitude, lastAtUtc: p.atUtc, speedKmh: p.speedKmh, distanceKm: p.distanceKm, state: p.state, tripId: p.tripId }
          : r)),
      }));
      if (p.latitude && p.longitude) {
        setTrails((t) => ({ ...t, [p.repId]: [...(t[p.repId] ?? []), [p.latitude, p.longitude] as [number, number]].slice(-400) }));
      }
    });

    conn.on("Activity", (a: Activity) => {
      patch((live) => ({
        ...live,
        activity: [a, ...live.activity].slice(0, 40),
        visitsDone: live.visitsDone + (a.kind === "CheckIn" ? 1 : 0),
        reps: live.reps.map((r) => (r.repId === a.repId
          ? {
            ...r,
            visitsDone: r.visitsDone + (a.kind === "CheckIn" ? 1 : 0),
            currentCustomer: a.kind === "CheckIn" ? a.customerName : a.kind === "CheckOut" ? null : r.currentCustomer,
            state: a.kind === "CheckIn" ? "InVisit" : a.kind === "TripClosed" ? "Finished" : r.state,
          }
          : r)),
      }));
      setFlash(a.repId);
      clearTimeout(flashTimer.current);
      flashTimer.current = setTimeout(() => setFlash(null), 2500);
    });

    conn.on("Alert", (alert: Alert) => {
      patch((live) => ({
        ...live,
        openAlerts: live.openAlerts + 1,
        alerts: [alert, ...live.alerts].slice(0, 50),
        reps: live.reps.map((r) => (r.repId === alert.repId ? { ...r, openAlerts: r.openAlerts + 1 } : r)),
      }));
      playChime();
      toast.warning(`${alert.repName}: تنبيه ميداني`, alert.message);
    });

    conn.onreconnecting(() => setStatus("connecting"));
    conn.onreconnected(() => {
      setStatus("live");
      void queryClient.invalidateQueries({ queryKey: ["field", "live"] });
    });
    conn.onclose(() => setStatus("offline"));

    let stopped = false;
    const start = setTimeout(() => {
      conn.start().then(() => !stopped && setStatus("live")).catch(() => setStatus("offline"));
    }, 0);

    return () => {
      stopped = true;
      clearTimeout(start);
      void conn.stop();
    };
  }, [enabled, queryClient]);

  return { status, trails, flash };
}
