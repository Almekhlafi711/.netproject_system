import { api } from "../../lib/api";

export type ApprovalBox = "Mine" | "Pending" | "Requested" | "History";
export type ApprovalDecision = "Approve" | "Reject" | "Return";

export interface ApprovalStep { action: string; level: number; levelName: string; actorName: string; note: string | null; atUtc: string }

export interface ApprovalCard {
  id: string; type: string; sourceId: string; title: string; reference: string | null; reason: string; amount: number; documentValue: number;
  requestedByName: string; requestedAtUtc: string; requiredLevel: number; currentLevel: number; currentLevelName: string;
  status: "Pending" | "Approved" | "Rejected" | "Returned" | "Cancelled"; dueAtUtc: string; overdue: boolean; escalationCount: number;
  decidedAtUtc: string | null; decidedByName: string | null; decisionNote: string | null; canDecide: boolean; isMine: boolean; steps: ApprovalStep[];
}

export interface ApprovalStats {
  awaitingMe: number; pendingInScope: number; overdue: number; escalatedOpen: number; decidedToday: number; averageDecisionHours: number;
  byType: { type: string; pending: number }[];
}

export interface DecisionResult { requestId: string; status: string; currentLevel: number; requiredLevel: number; final: boolean }

export const approvalsApi = {
  list: (box: ApprovalBox, type?: string) => api.get<ApprovalCard[]>(`/api/v1/gov/approvals?box=${box}${type ? `&type=${type}` : ""}`),
  stats: () => api.get<ApprovalStats>("/api/v1/gov/approvals/stats"),
  decide: (id: string, decision: ApprovalDecision, note?: string | null) => api.post<DecisionResult>(`/api/v1/gov/approvals/${id}/decide`, { decision, note }),
};

export const levelNames = ["المشرف الميداني", "مدير المبيعات", "الإدارة العليا"];

export const statusInfo: Record<ApprovalCard["status"], { label: string; tone: "amber" | "green" | "red" | "slate" | "blue" }> = {
  Pending: { label: "بانتظار القرار", tone: "amber" },
  Approved: { label: "معتمد", tone: "green" },
  Rejected: { label: "مرفوض", tone: "red" },
  Returned: { label: "معاد للتعديل", tone: "blue" },
  Cancelled: { label: "ملغى", tone: "slate" },
};

export const stepLabels: Record<string, string> = {
  Submitted: "قُدّم الطلب",
  Approved: "اعتماد",
  Rejected: "رفض",
  Returned: "إعادة للتعديل",
  Escalated: "تصعيد آلي",
  Cancelled: "إلغاء",
};

/** رسالة القرار للمستخدم: نهائي أم أُحيل للمستوى التالي. */
export function decisionMessage(r: DecisionResult, decision: ApprovalDecision) {
  if (decision === "Reject") return "رُفض الطلب وأُبلغ صاحبه";
  if (decision === "Return") return "أُعيد الطلب لصاحبه للتعديل";
  return r.final ? "اعتُمد الطلب ونُفّذ أثره" : `اعتمدتَ مستواك، وأُحيل إلى ${levelNames[r.currentLevel - 1]}`;
}
