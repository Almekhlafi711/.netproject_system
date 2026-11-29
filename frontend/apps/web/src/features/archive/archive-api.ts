import { api, getAccessToken } from "../../lib/api";
import { LOCALE } from "../../lib/format";

// أنواع واجهة الأرشيف (مطابقة لـ ArchiveModels.cs في الخادم)

export type DocType = "Contract" | "Invoice" | "Receipt" | "InventoryReport" | "SettlementMinutes" | "RoutePlan" | "AssetCustody" | "DeliveryNote" | "Other";

export const docTypes: { value: DocType; label: string; tone: "blue" | "green" | "amber" | "violet" | "slate" }[] = [
  { value: "Contract", label: "عقد", tone: "green" },
  { value: "Invoice", label: "فاتورة", tone: "amber" },
  { value: "Receipt", label: "سند قبض", tone: "green" },
  { value: "InventoryReport", label: "تقرير جرد", tone: "slate" },
  { value: "SettlementMinutes", label: "محضر تسوية", tone: "amber" },
  { value: "RoutePlan", label: "خطة سير", tone: "blue" },
  { value: "AssetCustody", label: "عهدة أصل", tone: "violet" },
  { value: "DeliveryNote", label: "مستند استلام", tone: "blue" },
  { value: "Other", label: "أخرى", tone: "slate" },
];

export const docTypeOf = (value: string) => docTypes.find((d) => d.value === value) ?? docTypes[docTypes.length - 1]!;

export interface ArchiveItem {
  id: string;
  title: string;
  documentType: DocType;
  referenceNumber: string;
  status: "Open" | "Locked";
  currentVersion: number;
  attachmentsCount: number;
  createdByName: string;
  createdAtUtc: string;
  modifiedAtUtc: string | null;
}

export interface ArchiveStats { total: number; locked: number; versions: number; pendingRequests: number }

export interface ArchiveVersion { version: number; title: string; status: string; reason: string; byName: string; atUtc: string; isOverride: boolean }

export interface ArchiveAttachment { id: string; fileName: string; contentType: string; sizeBytes: number; sha256: string; uploadedByName: string; uploadedAtUtc: string; addedInVersion: number }

export interface EditRequest {
  id: string;
  recordId: string;
  recordTitle: string;
  requestedByName: string;
  requestedAtUtc: string;
  reason: string;
  proposedChange: string;
  proposedTitle: string | null;
  status: "Pending" | "Approved" | "Rejected";
  reviewedByName: string | null;
  reviewedAtUtc: string | null;
  reviewNote: string | null;
  canReview: boolean;
}

export interface ArchiveDetail {
  id: string;
  title: string;
  documentType: DocType;
  referenceNumber: string;
  description: string | null;
  status: "Open" | "Locked";
  currentVersion: number;
  lastReason: string | null;
  createdAtUtc: string;
  versions: ArchiveVersion[];
  attachments: ArchiveAttachment[];
  pendingRequest: EditRequest | null;
}

interface Page<T> { items: T[]; totalCount: number }

export interface ArchiveInsights {
  byType: { type: DocType; count: number }[];
  activity: { date: string; count: number }[];
  recent: { recordId: string; title: string; version: number; reason: string; byName: string; atUtc: string; isOverride: boolean }[];
}

export const archiveApi = {
  stats: () => api.get<ArchiveStats>("/api/v1/archive/stats"),
  insights: (days: number) => api.get<ArchiveInsights>(`/api/v1/archive/insights?days=${days}`),
  list: (q: { page: number; search: string; status: string; type: string }) =>
    api.get<Page<ArchiveItem>>(
      `/api/v1/archive/records?page=${q.page}&pageSize=15&search=${encodeURIComponent(q.search)}${q.status ? `&status=${q.status}` : ""}${q.type ? `&type=${q.type}` : ""}`,
    ),
  detail: (id: string) => api.get<ArchiveDetail>(`/api/v1/archive/records/${id}`),
  create: (body: { title: string; documentType: DocType; referenceNumber: string; description?: string }) =>
    api.post<string>("/api/v1/archive/records", body),
  lock: (id: string) => api.post<void>(`/api/v1/archive/records/${id}/lock`),
  requestEdit: (id: string, body: { reason: string; proposedChange: string; proposedTitle?: string }) =>
    api.post<string>(`/api/v1/archive/records/${id}/edit-requests`, body),
  requests: (status: string) => api.get<Page<EditRequest>>(`/api/v1/archive/edit-requests?pageSize=100${status ? `&status=${status}` : ""}`),
  review: (id: string, approve: boolean, note?: string) => api.post<void>(`/api/v1/archive/edit-requests/${id}/review`, { approve, note }),
  override: (id: string, body: { reason: string; impact: string; newTitle?: string }) => api.post<void>(`/api/v1/archive/records/${id}/override`, body),

  /** رفع ملفات (multipart). يستخدم fetch مباشرة لأن الجسم ليس JSON. */
  async attach(id: string, files: File[]) {
    const form = new FormData();
    files.forEach((f) => form.append("files", f));
    const response = await fetch(`/api/v1/archive/records/${id}/attachments`, {
      method: "POST",
      body: form,
      headers: { Authorization: `Bearer ${getAccessToken() ?? ""}` },
    });
    if (!response.ok) {
      const problem = (await response.json().catch(() => null)) as { detail?: string; title?: string } | null;
      throw new Error(problem?.detail ?? problem?.title ?? "تعذر رفع الملفات");
    }
  },

  /** تنزيل مرفق عبر الـ API (بالتوكن)، ثم فتحه في المتصفح. لا روابط مباشرة للملفات. */
  async download(recordId: string, attachment: ArchiveAttachment) {
    const response = await fetch(`/api/v1/archive/records/${recordId}/attachments/${attachment.id}`, {
      headers: { Authorization: `Bearer ${getAccessToken() ?? ""}` },
    });
    if (!response.ok) throw new Error("تعذر تنزيل الملف");
    const url = URL.createObjectURL(await response.blob());
    const a = Object.assign(document.createElement("a"), { href: url, download: attachment.fileName });
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
  },
};

export const formatSize = (bytes: number) =>
  bytes < 1024 ? `${bytes} B` : bytes < 1048576 ? `${(bytes / 1024).toFixed(0)} KB` : `${(bytes / 1048576).toFixed(1)} MB`;

export const formatDate = (iso: string) => new Date(iso).toLocaleDateString(LOCALE, { day: "numeric", month: "short", year: "numeric" });

export const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString(LOCALE, { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
