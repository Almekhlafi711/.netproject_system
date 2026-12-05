import {
  getCrmCustomers, getCrmCustomersById, getCrmCustomersStats, putCrmCustomersByIdCreditHold, putCrmCustomersByIdFieldProfile,
  type AssignmentResponse, type CustomerDetail as GeneratedCustomerDetail, type CustomerListItem, type CustomerOrigin, type CustomerSegment,
  type CustomerStats as GeneratedCustomerStats, type CustomerStatus as GeneratedCustomerStatus, type DebtResponsibility,
  type FieldProfileRequest,
} from "@smartrep/api-client";
import { api } from "../../lib/api";

// العملاء على العميل المولَّد من العقد (F3.11): العميل نسخة قراءة من مجال العملاء في نظام الشركة (ERP) تُحدَّث بالمزامنة
// (ADR-0009، F3.6)، فلا دالة هنا لإنشائه أو تعديل بياناته التجارية أو حده الائتماني أو حالته. وما تملكه المنصة: الملف الميداني
// (D3.5) وإيقاف الآجل الميداني (D3.2) والإسناد. والمستهدفون والإسناد والوكلاء على الطلبات اليدوية حتى تُعاد صياغتها في
// F3.7–F3.9.

export type Segment = CustomerSegment;
export type CustomerStatus = GeneratedCustomerStatus;
export type Debt = Exclude<DebtResponsibility, null>;
export type ProspectStatus = "Pending" | "Approved" | "Rejected";
export type PartnerKind = "Distributor" | "Agent";

export const segments: { value: Segment; label: string; color: string }[] = [
  { value: "Wholesale", label: "جملة", color: "#2f6fa8" },
  { value: "Retail", label: "بقالة / تجزئة", color: "#0f766e" },
  { value: "Supermarket", label: "سوبرماركت", color: "#7c3aed" },
  { value: "HoReCa", label: "مطاعم ومقاهي", color: "#c2410c" },
  { value: "Kiosk", label: "كشك", color: "#b45309" },
  { value: "Institution", label: "مؤسسات", color: "#475569" },
];

export const segmentOf = (value: Segment) => segments.find((s) => s.value === value) ?? segments[0]!;

export const termsLabel = (days: number) => (days === 0 ? "نقدي" : `آجل ${days} يوماً`);

export type CustomerItem = CustomerListItem;
export type CustomerStats = GeneratedCustomerStats;
export type Assignment = AssignmentResponse;
export type CustomerDetail = GeneratedCustomerDetail;

/** من أين جاء العميل (F3.14)، ومنه يُؤخذ بدء تعامله: عميل التحميل الأول لا يُعرف بدء تعامله إلا من تاريخ موثوق في الـ ERP. */
export const originLabels: Record<CustomerOrigin, string> = {
  Platform: "فُتح في المنصة",
  ErpIncremental: "فُتح في الـ ERP",
  BulkLoad: "التحميل الأول من الـ ERP",
};
/** ما تملكه المنصة من العميل (D3.5): الشريحة والمنطقة والموقع المؤكد وجهة الاتصال والملاحظات. */
export type FieldProfileInput = FieldProfileRequest;

export interface RepPortfolio { repId: string; name: string; teamId: string | null; customers: number; active: number; totalCreditLimit: number }

export interface AssignmentLogItem {
  customerId: string;
  customerCode: string;
  customerName: string;
  repName: string;
  previousRepName: string | null;
  validFrom: string;
  debtResponsibility: Debt | null;
  reason: string | null;
  assignedByName: string;
  assignedAtUtc: string;
}

export interface Prospect {
  id: string;
  name: string;
  segment: Segment;
  branchId: string;
  territoryId: string | null;
  territoryName: string | null;
  contactPerson: string | null;
  phone: string | null;
  city: string | null;
  address: string | null;
  latitude: number | null;
  longitude: number | null;
  estimatedMonthlyPurchases: number | null;
  notes: string | null;
  submittedById: string;
  submittedByName: string;
  submittedAtUtc: string;
  status: ProspectStatus;
  reviewedByName: string | null;
  reviewedAtUtc: string | null;
  reviewNote: string | null;
  customerId: string | null;
  canReview: boolean;
}

export interface Partner {
  id: string;
  code: string;
  name: string;
  kind: PartnerKind;
  branchId: string;
  branchName: string | null;
  territoryId: string | null;
  territoryName: string | null;
  contactPerson: string | null;
  phone: string | null;
  city: string | null;
  address: string | null;
  tradeDiscountPercent: number;
  paymentTermDays: number;
  creditLimit: number;
  contractStart: string;
  contractEnd: string | null;
  contractState: "Active" | "Expiring" | "Expired";
  daysToExpiry: number | null;
  notes: string | null;
  isActive: boolean;
  tiers: { minQuantity: number; bonusPercent: number }[];
}

export interface PartnerInput {
  name: string;
  kind: PartnerKind;
  territoryId?: string | null;
  contactPerson?: string | null;
  phone?: string | null;
  city?: string | null;
  address?: string | null;
  tradeDiscountPercent: number;
  paymentTermDays: number;
  creditLimit: number;
  contractStart: string;
  contractEnd?: string | null;
  notes?: string | null;
  tiers: { minQuantity: number; bonusPercent: number }[];
}

export interface Territory { id: string; branchId: string; branchName: string; code: string; name: string; isActive: boolean }

interface Page<T> { items: T[]; totalCount: number }

const qs = (params: Record<string, string | number | boolean | undefined | null>) =>
  Object.entries(params)
    .filter(([, v]) => v !== undefined && v !== null && v !== "")
    .map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`)
    .join("&");

export const customersApi = {
  list: (q: { page: number; pageSize?: number; search?: string; status?: CustomerStatus | ""; segment?: Segment | ""; territoryId?: string; repId?: string; unassigned?: boolean }) =>
    getCrmCustomers({
      Page: q.page, PageSize: q.pageSize ?? 20, Search: q.search || undefined, Status: q.status || undefined, Segment: q.segment || undefined,
      TerritoryId: q.territoryId || undefined, RepId: q.repId || undefined, Unassigned: q.unassigned || undefined,
    }),
  stats: () => getCrmCustomersStats(),
  detail: (id: string) => getCrmCustomersById(id),
  fieldProfile: (id: string, profile: FieldProfileInput) => putCrmCustomersByIdFieldProfile(id, profile),
  creditHold: (id: string, hold: boolean, reason: string | null) => putCrmCustomersByIdCreditHold(id, { hold, reason }),

  assign: (body: { customerIds: string[]; repId: string; effectiveFrom?: string | null; debtResponsibility: Debt; reason?: string | null }) =>
    api.post<number>("/api/v1/crm/assignments", body),
  reps: () => api.get<RepPortfolio[]>("/api/v1/crm/assignments/reps"),
  log: (q: { page: number; search?: string; repId?: string }) => api.get<Page<AssignmentLogItem>>(`/api/v1/crm/assignments/log?${qs({ pageSize: 20, ...q })}`),

  prospects: (status: ProspectStatus | "") => api.get<Page<Prospect>>(`/api/v1/crm/prospects?${qs({ pageSize: 100, status })}`),
  prospectCounts: () => api.get<{ pending: number; approved: number; rejected: number }>("/api/v1/crm/prospects/counts"),
  submitProspect: (body: Record<string, unknown>) => api.post<string>("/api/v1/crm/prospects", body),
  approveProspect: (id: string, body: { creditLimit: number; paymentTermDays: number; priceListId?: string | null; assignToSubmitter: boolean; note?: string | null }) =>
    api.post<string>(`/api/v1/crm/prospects/${id}/approve`, body),
  rejectProspect: (id: string, reason: string) => api.post<void>(`/api/v1/crm/prospects/${id}/reject`, { reason }),

  partners: (kind?: PartnerKind | "") => api.get<Partner[]>(`/api/v1/crm/partners?${qs({ kind })}`),
  createPartner: (partner: PartnerInput) => api.post<string>("/api/v1/crm/partners", { partner }),
  updatePartner: (id: string, partner: PartnerInput) => api.put<void>(`/api/v1/crm/partners/${id}`, partner),
  setPartnerActive: (id: string, active: boolean) => api.put<void>(`/api/v1/crm/partners/${id}/active`, { active }),

  territories: () => api.get<Page<Territory>>("/api/v1/org/territories?pageSize=200"),
};

export const debtLabels: Record<Debt, string> = {
  PreviousRep: "الدين السابق يبقى على المندوب السابق",
  NewRep: "الدين القائم ينتقل للمندوب الجديد",
};
