import { api } from "../../lib/api";

// أنواع واجهة العملاء (مطابقة لـ CustomerQueries/ProspectFeatures/PartnerFeatures في الخادم)

export type Segment = "Retail" | "Wholesale" | "Supermarket" | "HoReCa" | "Kiosk" | "Institution";
export type CustomerStatus = "Active" | "Suspended";
export type Debt = "PreviousRep" | "NewRep";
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

export interface CustomerItem {
  id: string;
  code: string;
  name: string;
  segment: Segment;
  status: CustomerStatus;
  branchId: string;
  branchName: string | null;
  territoryId: string | null;
  territoryName: string | null;
  currentRepId: string | null;
  currentRepName: string | null;
  phone: string | null;
  city: string | null;
  creditLimit: number;
  paymentTermDays: number;
  priceListName: string | null;
  hasLocation: boolean;
  latitude: number | null;
  longitude: number | null;
  createdAtUtc: string;
  /** الرصيد المفتوح والمتجاوز للاستحقاق منه وآخر بيع (من وحدة المبيعات). */
  balance: number;
  overdue: number;
  lastSale: string | null;
  contactPerson: string | null;
}

export interface CustomerStats {
  total: number;
  active: number;
  suspended: number;
  unassigned: number;
  withoutLocation: number;
  newThisMonth: number;
  totalCreditLimit: number;
  bySegment: { segment: Segment; count: number }[];
}

export interface Assignment {
  id: string;
  repId: string;
  repName: string;
  validFrom: string;
  validTo: string | null;
  isCurrent: boolean;
  debtResponsibility: Debt | null;
  reason: string | null;
  previousRepName: string | null;
  assignedByName: string;
  assignedAtUtc: string;
}

export interface CustomerDetail {
  id: string;
  code: string;
  name: string;
  legalName: string | null;
  segment: Segment;
  status: CustomerStatus;
  statusReason: string | null;
  branchId: string;
  branchName: string | null;
  territoryId: string | null;
  territoryName: string | null;
  contactPerson: string | null;
  phone: string | null;
  city: string | null;
  address: string | null;
  latitude: number | null;
  longitude: number | null;
  geofenceMeters: number | null;
  taxNumber: string | null;
  commercialRegister: string | null;
  notes: string | null;
  creditLimit: number;
  paymentTermDays: number;
  priceListId: string | null;
  priceListName: string | null;
  currentRepId: string | null;
  currentRepName: string | null;
  sourceProspectId: string | null;
  createdAtUtc: string;
  modifiedAtUtc: string | null;
  assignments: Assignment[];
}

export interface CustomerProfileInput {
  name: string;
  legalName?: string | null;
  segment: Segment;
  territoryId?: string | null;
  contactPerson?: string | null;
  phone?: string | null;
  city?: string | null;
  address?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  geofenceMeters?: number | null;
  taxNumber?: string | null;
  commercialRegister?: string | null;
  notes?: string | null;
}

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
  list: (q: { page: number; pageSize?: number; search?: string; status?: string; segment?: string; territoryId?: string; repId?: string; unassigned?: boolean }) =>
    api.get<Page<CustomerItem>>(`/api/v1/crm/customers?${qs({ pageSize: 20, ...q })}`),
  stats: () => api.get<CustomerStats>("/api/v1/crm/customers/stats"),
  detail: (id: string) => api.get<CustomerDetail>(`/api/v1/crm/customers/${id}`),
  create: (body: { branchId?: string | null; profile: CustomerProfileInput; creditLimit: number; paymentTermDays: number; priceListId?: string | null; repId?: string | null }) =>
    api.post<string>("/api/v1/crm/customers", body),
  update: (id: string, profile: CustomerProfileInput) => api.put<void>(`/api/v1/crm/customers/${id}`, profile),
  credit: (id: string, body: { creditLimit: number; paymentTermDays: number; priceListId: string | null }) => api.put<void>(`/api/v1/crm/customers/${id}/credit`, body),
  setStatus: (id: string, status: CustomerStatus, reason?: string) => api.put<void>(`/api/v1/crm/customers/${id}/status`, { status, reason }),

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
