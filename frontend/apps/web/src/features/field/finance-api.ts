import { api, getAccessToken } from "../../lib/api";

// مالية الميدان: المصروفات، الإغلاق اليومي، العهد (مطابقة لـ Field.Application.Finance)

export type ExpenseCategory = "Fuel" | "Meals" | "Maintenance" | "Parking" | "Loading" | "Communication" | "Other";
export type ExpenseStatus = "Approved" | "PendingApproval" | "Rejected";
export type ClosingStatus = "Closed" | "PendingApproval" | "Returned";
export type CustodyKind = "Cash" | "Asset";
export type CustodyStatus = "PendingApproval" | "Approved" | "Delivered" | "Settled" | "Rejected";

export const categoryInfo: Record<ExpenseCategory, { label: string; emoji: string; color: string }> = {
  Fuel: { label: "وقود", emoji: "⛽", color: "#ea580c" },
  Meals: { label: "وجبات", emoji: "🍽️", color: "#ca8a04" },
  Maintenance: { label: "صيانة", emoji: "🔧", color: "#64748b" },
  Parking: { label: "مواقف ورسوم", emoji: "🅿️", color: "#2563eb" },
  Loading: { label: "تحميل وتنزيل", emoji: "📦", color: "#7c3aed" },
  Communication: { label: "اتصالات", emoji: "📱", color: "#0891b2" },
  Other: { label: "أخرى", emoji: "🧾", color: "#475569" },
};

export const expenseStatusInfo: Record<ExpenseStatus, { label: string; tone: "green" | "amber" | "red" }> = {
  Approved: { label: "معتمد", tone: "green" },
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Rejected: { label: "مرفوض", tone: "red" },
};

export const closingStatusInfo: Record<ClosingStatus, { label: string; tone: "green" | "amber" | "blue" }> = {
  Closed: { label: "مُقفل", tone: "green" },
  PendingApproval: { label: "بانتظار المشرف", tone: "amber" },
  Returned: { label: "معاد للتصحيح", tone: "blue" },
};

export const custodyStatusInfo: Record<CustodyStatus, { label: string; tone: "amber" | "blue" | "violet" | "green" | "red" }> = {
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Approved: { label: "معتمدة — للتسليم", tone: "blue" },
  Delivered: { label: "مسلّمة لصاحبها", tone: "violet" },
  Settled: { label: "مسوّاة", tone: "green" },
  Rejected: { label: "مرفوضة", tone: "red" },
};

export interface ExpenseRow {
  id: string; date: string; spentAtUtc: string; repId: string; repName: string; category: ExpenseCategory; amount: number; description: string;
  status: ExpenseStatus; hasAttachment: boolean; decidedByName: string | null; decisionNote: string | null;
}
export interface ExpenseList { items: ExpenseRow[]; approved: number; pending: number; autoApproveMax: number; byCategory: { category: ExpenseCategory; amount: number; count: number }[] }

// F3.13: حقول التكلفة والهامش وقيمة المخزون («?:») لا يرسلها الخادم لمن لا يملك catalog.cost.read؛ الشاشات تخفيها بـ useCanSeeCost.
export interface ClosingView {
  id: string; date: string; repId: string; repName: string; visits: number; plannedStops: number; distanceKm: number; invoices: number; salesTotal: number;
  cashSales: number; creditSales: number; cashCollected: number; otherCollected: number; returnsTotal: number; margin?: number; expensesTotal: number;
  expectedCash: number; reimbursement: number; actualCash: number; cashVariance: number; tolerance: number; denominations: Record<string, number> | null;
  notes: string | null; status: ClosingStatus; submittedAtUtc: string; decidedByName: string | null; decisionNote: string | null;
}
export interface ClosingPreview {
  hasTrip: boolean; tripStatus: string | null; date: string | null; visits: number; plannedStops: number; distanceKm: number; invoices: number; salesTotal: number;
  cashSales: number; creditSales: number; cashCollected: number; otherCollected: number; returnsTotal: number; expensesTotal: number; expectedCash: number;
  reimbursement: number; tolerance: number; pendingOperations: number; hasOpenVisit: boolean; denominations: number[]; latest: ClosingView | null;
}
export interface ClosingResult { id: string; status: ClosingStatus; expectedCash: number; actualCash: number; variance: number; tolerance: number }

export interface CustodyView {
  id: string; number: string; holderId: string; holderName: string; kind: CustodyKind; title: string; description: string | null; amount: number;
  requestedByName: string; requestedAtUtc: string; status: CustodyStatus; approvedByName: string | null; approvedAtUtc: string | null;
  deliveredByName: string | null; deliveredAtUtc: string | null; hasDeliveryAttachment: boolean; settledByName: string | null; settledAtUtc: string | null;
  settledAmount: number | null; settlementNote: string | null; hasSettlementAttachment: boolean; rejectReason: string | null; canManage: boolean;
}

const qs = (p: Record<string, string | undefined>) => Object.entries(p).filter(([, v]) => v).map(([k, v]) => `${k}=${encodeURIComponent(v!)}`).join("&");

/** رفع نموذج multipart (المرفقات) بنفس توكن الجلسة. */
async function upload<T>(path: string, form: FormData): Promise<T> {
  const response = await fetch(path, { method: "POST", body: form, headers: { Authorization: `Bearer ${getAccessToken() ?? ""}`, "Accept-Language": "ar" } });
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { detail?: string; title?: string } | null;
    throw new Error(problem?.detail ?? problem?.title ?? "تعذر الرفع");
  }
  return response.status === 204 ? (undefined as T) : (await response.json()) as T;
}

export const financeApi = {
  expenses: (q: { from?: string; to?: string; status?: string; repId?: string } = {}) => api.get<ExpenseList>(`/api/v1/field/expenses?${qs(q)}`),
  recordExpense: (category: ExpenseCategory, amount: number, description: string, file: File | null) => {
    const form = new FormData();
    form.set("category", category);
    form.set("amount", String(amount));
    form.set("description", description);
    if (file) form.set("file", file);
    return upload<{ id: string; status: ExpenseStatus }>("/api/v1/field/me/expenses", form);
  },
  closingPreview: () => api.get<ClosingPreview>("/api/v1/field/me/closing"),
  submitClosing: (body: { actualCash: number; denominations?: Record<string, number>; notes?: string | null }) => api.post<ClosingResult>("/api/v1/field/me/closing", body),
  closings: (q: { from?: string; to?: string; status?: string } = {}) => api.get<ClosingView[]>(`/api/v1/field/closings?${qs(q)}`),
  custodies: (status?: string) => api.get<CustodyView[]>(`/api/v1/field/custodies?${qs({ status })}`),
  requestCustody: (body: { holderId?: string | null; kind: CustodyKind; title: string; description?: string | null; amount: number }) => api.post<string>("/api/v1/field/custodies", body),
  deliver: (id: string, file: File | null) => {
    const form = new FormData();
    if (file) form.set("file", file);
    return upload<void>(`/api/v1/field/custodies/${id}/deliver`, form);
  },
  settle: (id: string, settledAmount: number, note: string, file: File | null) => {
    const form = new FormData();
    form.set("settledAmount", String(settledAmount));
    form.set("note", note);
    if (file) form.set("file", file);
    return upload<void>(`/api/v1/field/custodies/${id}/settle`, form);
  },
  /** تنزيل مرفق مع التوكن (لا يمكن وضع التوكن في رابط عادي). */
  openAttachment: async (kind: "Expense" | "CustodyDelivery" | "CustodySettlement", id: string) => {
    const response = await fetch(`/api/v1/field/attachments/${kind}/${id}`, { headers: { Authorization: `Bearer ${getAccessToken() ?? ""}` } });
    if (!response.ok) throw new Error("تعذر فتح المرفق");
    const url = URL.createObjectURL(await response.blob());
    window.open(url, "_blank", "noopener");
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  },
};
