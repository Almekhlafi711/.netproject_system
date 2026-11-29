import { api } from "../../lib/api";
import { LOCALE } from "../../lib/format";

// أنواع واجهة التخطيط (مطابقة لـ RoutePlanQueries/TargetFeatures في الخادم)

export type PlanPeriod = "Daily" | "Weekly" | "Monthly";
export type PlanStatus = "Draft" | "PendingApproval" | "Published" | "Returned";
export type VisitPurpose = "Sales" | "Collection" | "Survey" | "Merchandising";

export const periodLabels: Record<PlanPeriod, string> = { Daily: "يومية", Weekly: "أسبوعية", Monthly: "شهرية" };

export const statusInfo: Record<PlanStatus, { label: string; tone: "slate" | "amber" | "green" | "red" }> = {
  Draft: { label: "مسودة", tone: "slate" },
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Published: { label: "منشورة للمندوب", tone: "green" },
  Returned: { label: "معادة للتعديل", tone: "red" },
};

export const purposes: { value: VisitPurpose; label: string; color: string }[] = [
  { value: "Sales", label: "بيع", color: "#2f6fa8" },
  { value: "Collection", label: "تحصيل", color: "#2f7d4f" },
  { value: "Survey", label: "استطلاع", color: "#7c3aed" },
  { value: "Merchandising", label: "عرض بضاعة", color: "#c2410c" },
];

export const purposeOf = (p: VisitPurpose) => purposes.find((x) => x.value === p) ?? purposes[0]!;

export interface PlanSummary {
  id: string;
  title: string;
  repId: string;
  repName: string;
  period: PlanPeriod;
  startDate: string;
  endDate: string;
  status: PlanStatus;
  stopsCount: number;
  customersCount: number;
  activeDays: number;
  preparedByName: string;
  reviewedByName: string | null;
  reviewNote: string | null;
  submittedAtUtc: string | null;
  publishedAtUtc: string | null;
  canEdit: boolean;
  canApprove: boolean;
}

export interface Stop {
  id: string;
  date: string;
  sequence: number;
  customerId: string;
  customerCode: string;
  customerName: string;
  purpose: VisitPurpose;
  plannedTime: string | null;
  notes: string | null;
  latitude: number | null;
  longitude: number | null;
}

export interface PlanDetail { plan: PlanSummary; stops: Stop[] }

export interface DayRoute { repId: string; repName: string | null; date: string; planId: string | null; planTitle: string | null; stops: Stop[] }

export interface RepCoverage { repId: string; name: string; teamId: string | null; hasPlan: boolean; status: PlanStatus | null; planId: string | null; stops: number }

export interface Overview { weekStart: string; weekEnd: string; pendingApproval: number; published: number; drafts: number; reps: RepCoverage[] }

export interface PoolCustomer { id: string; code: string; name: string; segment: string; latitude: number | null; longitude: number | null; address: string | null }

export interface Target {
  id: string;
  repId: string;
  repName: string;
  month: string;
  amountTarget: number;
  quantityTarget: number;
  status: "Draft" | "Approved";
  setByName: string;
  approvedByName: string | null;
  approvedAtUtc: string | null;
  notes: string | null;
  lines: { category: string; amount: number; quantity: number; sharePercent: number; actualAmount: number; actualQuantity: number; achievement: number }[];
  canEdit: boolean;
  canApprove: boolean;
  /** الإنجاز من الفواتير المرحّلة: بالقيمة والكمية والمزيج (بحد أقصى هدف كل فئة)، ووتيرة الشهر (نسبة أيام العمل المنقضية). */
  progress: {
    actualAmount: number; actualQuantity: number; amountAchievement: number; quantityAchievement: number; mixAchievement: number; pace: number; offTargetSales: number;
  } | null;
}

interface Page<T> { items: T[]; totalCount: number }

export const planningApi = {
  overview: () => api.get<Overview>("/api/v1/planning/overview"),
  plans: (q: { page: number; status?: string; repId?: string; search?: string }) =>
    api.get<Page<PlanSummary>>(`/api/v1/planning/plans?pageSize=20&page=${q.page}${q.status ? `&status=${q.status}` : ""}${q.repId ? `&repId=${q.repId}` : ""}${q.search ? `&search=${encodeURIComponent(q.search)}` : ""}`),
  plan: (id: string) => api.get<PlanDetail>(`/api/v1/planning/plans/${id}`),
  create: (body: { repId: string; period: PlanPeriod; startDate: string; title?: string | null }) => api.post<string>("/api/v1/planning/plans", body),
  setStops: (id: string, stops: { date: string; sequence: number; customerId: string; purpose: VisitPurpose; plannedTime?: string | null; notes?: string | null }[]) =>
    api.put<void>(`/api/v1/planning/plans/${id}/stops`, { stops }),
  submit: (id: string) => api.post<PlanStatus>(`/api/v1/planning/plans/${id}/submit`),
  review: (id: string, approve: boolean, note?: string) => api.post<void>(`/api/v1/planning/plans/${id}/review`, { approve, note }),
  copy: (id: string) => api.post<string>(`/api/v1/planning/plans/${id}/copy`),
  repCustomers: (repId: string) => api.get<PoolCustomer[]>(`/api/v1/planning/reps/${repId}/customers`),
  day: (date: string, repId?: string) => api.get<DayRoute>(`/api/v1/planning/day?date=${date}${repId ? `&repId=${repId}` : ""}`),

  targets: (month: string) => api.get<Target[]>(`/api/v1/planning/targets?month=${month}`),
  saveTarget: (body: { repId: string; month: string; mix: { category: string; amount: number; quantity: number }[]; notes?: string | null }) =>
    api.put<string>("/api/v1/planning/targets", body),
  approveTarget: (id: string) => api.post<void>(`/api/v1/planning/targets/${id}/approve`),
  copyTargets: (month: string, growthPercent: number) => api.post<number>("/api/v1/planning/targets/copy", { month, growthPercent }),
};

/** التواريخ بصيغة ISO محلية (yyyy-mm-dd) دون تحويل منطقة زمنية. */
export const isoDate = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

export const addDays = (iso: string, days: number) => {
  const [y, m, d] = iso.split("-").map(Number);
  return isoDate(new Date(y!, m! - 1, d! + days));
};

export const datesBetween = (from: string, to: string) => {
  const out: string[] = [];
  for (let d = from; d <= to; d = addDays(d, 1)) out.push(d);
  return out;
};

export const dayName = (iso: string) => {
  const [y, m, d] = iso.split("-").map(Number);
  return new Date(y!, m! - 1, d!).toLocaleDateString(LOCALE, { weekday: "long" });
};

export const shortDate = (iso: string) => {
  const [y, m, d] = iso.split("-").map(Number);
  return new Date(y!, m! - 1, d!).toLocaleDateString(LOCALE, { day: "numeric", month: "short" });
};

/** أول يوم في الأسبوع (السبت، أسبوع العمل في اليمن). */
export const weekStartOf = (iso: string) => {
  const [y, m, d] = iso.split("-").map(Number);
  const date = new Date(y!, m! - 1, d!);
  const offset = (date.getDay() - 6 + 7) % 7;
  return addDays(iso, -offset);
};
