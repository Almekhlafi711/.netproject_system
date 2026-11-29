import { api } from "../../lib/api";

// ملاحظات أداء المشرف على المناديب (FR-39 / UC-29) — مطابقة لـ Notifications.Application.Notes

export type NoteKind = "Praise" | "Coaching" | "Warning";
export type NoteTopic = "Sales" | "Mix" | "Collection" | "Visits" | "Discipline" | "Profitability" | "Other";
export type NoteStatus = "Open" | "Acknowledged" | "Resolved";

export interface NoteView {
  id: string; repId: string; repName: string; teamId: string | null; authorId: string; authorName: string; kind: NoteKind; topic: NoteTopic;
  body: string; reference: string | null; followUpOn: string | null; overdue: boolean; status: NoteStatus; createdAtUtc: string;
  acknowledgedAtUtc: string | null; repReply: string | null; resolvedAtUtc: string | null; resolvedByName: string | null; outcome: string | null;
}

export interface RepNoteSummary {
  repId: string; repName: string; teamId: string | null; total: number; open: number; praise: number; coaching: number; warnings: number; overdue: number; lastNoteAtUtc: string | null;
}

export interface NewNote { repId: string; kind: NoteKind; topic: NoteTopic; body: string; reference?: string; followUpOn?: string }

export const notesApi = {
  mine: (status?: NoteStatus) => api.get<NoteView[]>(`/api/v1/notify/notes/mine${status ? `?status=${status}` : ""}`),
  list: (repId?: string, status?: NoteStatus) => {
    const p = new URLSearchParams();
    if (repId) p.set("repId", repId);
    if (status) p.set("status", status);
    return api.get<NoteView[]>(`/api/v1/notify/notes?${p}`);
  },
  summary: () => api.get<RepNoteSummary[]>("/api/v1/notify/notes/summary"),
  create: (note: NewNote) => api.post<string>("/api/v1/notify/notes", note),
  acknowledge: (id: string, text?: string) => api.post<void>(`/api/v1/notify/notes/${id}/ack`, { text }),
  resolve: (id: string, text?: string) => api.post<void>(`/api/v1/notify/notes/${id}/resolve`, { text }),
};

export const kindInfo: Record<NoteKind, { label: string; tone: "green" | "blue" | "red" }> = {
  Praise: { label: "إشادة", tone: "green" },
  Coaching: { label: "توجيه", tone: "blue" },
  Warning: { label: "تنبيه", tone: "red" },
};

export const topicLabel: Record<NoteTopic, string> = {
  Sales: "المبيعات",
  Mix: "مزيج المنتجات",
  Collection: "التحصيل",
  Visits: "الزيارات والالتزام بالخطة",
  Discipline: "الانضباط",
  Profitability: "الربحية والأسعار",
  Other: "أخرى",
};

export const statusInfo: Record<NoteStatus, { label: string; tone: "amber" | "blue" | "green" }> = {
  Open: { label: "بانتظار اطلاع المندوب", tone: "amber" },
  Acknowledged: { label: "اطّلع عليها", tone: "blue" },
  Resolved: { label: "أُغلقت المتابعة", tone: "green" },
};
