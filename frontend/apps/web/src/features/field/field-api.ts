import { api } from "../../lib/api";
import { LOCALE } from "../../lib/format";

// أنواع واجهة الميدان (مطابقة لـ FieldQueries/FieldCommands في الخادم)

export type RepState = "NotStarted" | "Moving" | "Stopped" | "InVisit" | "Offline" | "Finished";
export type VisitOutcome = "Sale" | "Collection" | "NoOrder" | "ShopClosed" | "Other";

export const stateInfo: Record<RepState, { label: string; color: string; tone: "green" | "blue" | "amber" | "slate" | "red" | "violet" }> = {
  Moving: { label: "في الطريق", color: "#2f6fa8", tone: "blue" },
  InVisit: { label: "في زيارة", color: "#16a34a", tone: "green" },
  Stopped: { label: "متوقف", color: "#d97706", tone: "amber" },
  Offline: { label: "انقطع الاتصال", color: "#dc2626", tone: "red" },
  Finished: { label: "أنهى يومه", color: "#7c3aed", tone: "violet" },
  NotStarted: { label: "لم يبدأ", color: "#94a3b8", tone: "slate" },
};

export const outcomeInfo: Record<VisitOutcome, { label: string; color: string }> = {
  Sale: { label: "بيع", color: "#2f6fa8" },
  Collection: { label: "تحصيل", color: "#16a34a" },
  NoOrder: { label: "بلا طلب", color: "#d97706" },
  ShopClosed: { label: "المحل مغلق", color: "#dc2626" },
  Other: { label: "أخرى", color: "#64748b" },
};

export const alertInfo: Record<string, { label: string; tone: "red" | "amber" | "blue" | "violet" }> = {
  OutsideGeofence: { label: "خارج النطاق", tone: "amber" },
  MockLocation: { label: "موقع محاكى", tone: "red" },
  LateVisit: { label: "تأخر عن زيارة", tone: "amber" },
  RouteDeviation: { label: "انحراف عن المسار", tone: "blue" },
  ImplausibleSpeed: { label: "قفزة سرعة مستحيلة", tone: "red" },
  UnplannedVisit: { label: "زيارة غير مخططة", tone: "violet" },
};

export interface TripSummary {
  id: string;
  repId: string;
  repName: string;
  date: string;
  status: "Open" | "Closed" | "ClosingPending";
  startedAtUtc: string;
  closedAtUtc: string | null;
  distanceKm: number;
  visits: number;
  plannedStops: number;
  plannedVisited: number;
  adherencePercent: number | null;
  exceptions: number;
  workMinutes: number;
  visitMinutes: number;
  suspiciousPoints: number;
}

export interface Visit {
  id: string;
  tripId: string;
  repId: string;
  repName: string;
  customerId: string;
  customerCode: string;
  customerName: string;
  planned: boolean;
  plannedSequence: number | null;
  checkInAtUtc: string;
  checkOutAtUtc: string | null;
  durationMinutes: number | null;
  distanceMeters: number;
  geofenceMeters: number;
  withinGeofence: boolean;
  isMockedLocation: boolean;
  exceptionReason: string | null;
  outcome: VisitOutcome | null;
  notes: string | null;
  status: "Open" | "Completed";
  latitude: number;
  longitude: number;
}

export interface StopView { customerId: string; customerName: string; sequence: number; plannedTime: string | null; latitude: number | null; longitude: number | null; state: "Pending" | "InProgress" | "Done"; visitId: string | null }

export interface Alert {
  id: string;
  type: string;
  severity: "Info" | "Warning" | "Critical";
  message: string;
  repId: string;
  repName: string;
  tripId: string | null;
  customerId: string | null;
  latitude: number | null;
  longitude: number | null;
  occurredAtUtc: string;
  acknowledged: boolean;
  acknowledgedByName: string | null;
}

export interface Activity { repId: string; repName: string; kind: "TripStarted" | "TripClosed" | "CheckIn" | "CheckOut"; customerName: string | null; withinGeofence: boolean | null; atUtc: string }

export interface RepLive {
  repId: string;
  name: string;
  teamId: string | null;
  tripId: string | null;
  state: RepState;
  latitude: number | null;
  longitude: number | null;
  lastAtUtc: string | null;
  speedKmh: number | null;
  distanceKm: number;
  visitsDone: number;
  planned: number;
  adherencePercent: number | null;
  currentCustomer: string | null;
  openAlerts: number;
  startedAtUtc: string | null;
  closedAtUtc: string | null;
}

export interface TeamLive {
  date: string;
  activeReps: number;
  inVisit: number;
  finished: number;
  notStarted: number;
  visitsDone: number;
  planned: number;
  distanceKm: number;
  openAlerts: number;
  exceptions: number;
  reps: RepLive[];
  alerts: Alert[];
  activity: Activity[];
}

export interface LivePosition { repId: string; repName: string; teamId: string | null; tripId: string; latitude: number; longitude: number; speedKmh: number | null; atUtc: string; distanceKm: number; state: RepState }

export interface TripDetail { trip: TripSummary; path: { lat: number; lng: number; atUtc: string; speedKmh: number | null; suspicious: boolean }[]; visits: Visit[]; plan: StopView[]; alerts: Alert[] }

export interface FieldCustomer { id: string; code: string; name: string; latitude: number | null; longitude: number | null; geofenceMeters: number; address: string | null }

export interface MyDay { date: string; trip: TripSummary | null; openVisit: Visit | null; plan: StopView[]; visits: Visit[]; customers: FieldCustomer[]; gpsIntervalSeconds: number }

export interface VisitStats { total: number; exceptions: number; planned: number; unplanned: number; averageMinutes: number | null; byOutcome: { outcome: VisitOutcome; count: number }[] }

export interface Position { latitude: number; longitude: number; accuracyMeters?: number | null; speedKmh?: number | null; isMocked: boolean; recordedAtUtc?: string }

interface Page<T> { items: T[]; totalCount: number }

const qs = (params: Record<string, string | number | boolean | undefined | null>) =>
  Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== "").map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join("&");

export const fieldApi = {
  live: () => api.get<TeamLive>("/api/v1/field/live"),
  trips: (q: { page: number; repId?: string; from?: string; to?: string; search?: string }) => api.get<Page<TripSummary>>(`/api/v1/field/trips?${qs({ pageSize: 20, ...q })}`),
  trip: (id: string) => api.get<TripDetail>(`/api/v1/field/trips/${id}`),
  visits: (q: { page: number; repId?: string; customerId?: string; exceptionsOnly?: boolean; from?: string; to?: string; search?: string; pageSize?: number }) =>
    api.get<Page<Visit>>(`/api/v1/field/visits?${qs({ pageSize: 20, ...q })}`),
  visitStats: (q: { from?: string; to?: string }) => api.get<VisitStats>(`/api/v1/field/visits/stats?${qs(q)}`),
  alerts: (q: { page: number; pageSize?: number; unacknowledged?: boolean; type?: string }) => api.get<Page<Alert>>(`/api/v1/field/alerts?${qs({ pageSize: 30, ...q })}`),
  acknowledge: (id: string) => api.post<void>(`/api/v1/field/alerts/${id}/acknowledge`),

  myDay: () => api.get<MyDay>("/api/v1/field/me/day"),
  startTrip: (position: Position | null) => api.post<string>("/api/v1/field/me/trip/start", { position }),
  points: (points: Position[]) => api.post<number>("/api/v1/field/me/trip/points", { points }),
  closeTrip: (position: Position | null) => api.post<void>("/api/v1/field/me/trip/close", { position }),
  checkIn: (customerId: string, position: Position, exceptionReason?: string | null) => api.post<string>("/api/v1/field/me/visits", { customerId, position, exceptionReason }),
  checkOut: (visitId: string, outcome: VisitOutcome, notes?: string | null) => api.post<void>(`/api/v1/field/me/visits/${visitId}/checkout`, { outcome, notes }),
};

/** المسافة بالمتر (Haversine) — للمعاينة في الواجهة فقط؛ الخادم يعيد الحساب ويقرر. */
export function meters(a: { latitude: number; longitude: number }, b: { latitude: number; longitude: number }) {
  const r = (x: number) => (x * Math.PI) / 180;
  const h = Math.sin(r(b.latitude - a.latitude) / 2) ** 2 + Math.cos(r(a.latitude)) * Math.cos(r(b.latitude)) * Math.sin(r(b.longitude - a.longitude) / 2) ** 2;
  return 6_371_000 * 2 * Math.asin(Math.sqrt(h));
}

export const clock = (iso: string | null) => (iso ? new Date(iso).toLocaleTimeString(LOCALE, { hour: "2-digit", minute: "2-digit" }) : "—");

export const minutesText = (m: number | null | undefined) => {
  if (m == null) return "—";
  if (m < 1) return "أقل من دقيقة";
  if (m < 60) return `${m} د`;
  return `${Math.floor(m / 60)} س ${m % 60} د`;
};

export const ago = (iso: string | null) => {
  if (!iso) return "—";
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return "الآن";
  if (s < 3600) return `منذ ${Math.floor(s / 60)} د`;
  return `منذ ${Math.floor(s / 3600)} س`;
};
