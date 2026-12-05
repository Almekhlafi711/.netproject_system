import { api } from "../../lib/api";

// أنواع واجهة المخزون (مطابقة لـ InventoryQueries في الخادم)

export type LocationKind = "Warehouse" | "Van";
export type MovementType = "Opening" | "TransferOut" | "TransferIn" | "Sale" | "Return" | "Adjustment";
export type TransferStatus = "InTransit" | "Received" | "PendingVariance" | "Settled";
export type RequestStatus = "Submitted" | "Loaded" | "Rejected" | "Cancelled";
export type CountStatus = "Submitted" | "Approved" | "Rejected";

export const movementInfo: Record<MovementType, { label: string; tone: "green" | "red" | "blue" | "amber" | "violet" | "slate" }> = {
  Opening: { label: "رصيد افتتاحي", tone: "slate" },
  TransferIn: { label: "وارد تحويل", tone: "green" },
  TransferOut: { label: "صادر تحويل", tone: "red" },
  Sale: { label: "بيع", tone: "blue" },
  Return: { label: "مرتجع", tone: "violet" },
  Adjustment: { label: "تسوية جرد", tone: "amber" },
};

export const transferInfo: Record<TransferStatus, { label: string; tone: "amber" | "green" | "red" | "slate" }> = {
  InTransit: { label: "في الطريق", tone: "amber" },
  Received: { label: "مستلم مطابق", tone: "green" },
  PendingVariance: { label: "بانتظار اعتماد الفروق", tone: "red" },
  Settled: { label: "مستلم بفروق معتمدة", tone: "slate" },
};

export const requestInfo: Record<RequestStatus, { label: string; tone: "amber" | "green" | "red" | "slate" }> = {
  Submitted: { label: "بانتظار التحميل", tone: "amber" },
  Loaded: { label: "حُمّل", tone: "green" },
  Rejected: { label: "مرفوض", tone: "red" },
  Cancelled: { label: "ملغى", tone: "slate" },
};

export const countInfo: Record<CountStatus, { label: string; tone: "amber" | "green" | "red" }> = {
  Submitted: { label: "بانتظار الاعتماد", tone: "amber" },
  Approved: { label: "معتمد ومسوّى", tone: "green" },
  Rejected: { label: "مرفوض", tone: "red" },
};

export const kindLabels: Record<string, string> = { Loading: "تحميل سيارة", Transfer: "تحويل", Return: "إرجاع للمستودع" };

// F3.13: حقول التكلفة والهامش وقيمة المخزون («?:») لا يرسلها الخادم لمن لا يملك catalog.cost.read؛ الشاشات تخفيها بـ useCanSeeCost.
export interface LocationSummary { id: string; code: string; name: string; kind: LocationKind; repId: string | null; repName: string | null; plateNumber: string | null; isActive: boolean; skus: number; units: number; value?: number }

export interface BalanceRow { locationId: string; locationName: string; locationKind: LocationKind; productId: string; productCode: string; productName: string; category: string; unit: string; quantity: number; unitCost?: number; value?: number; updatedAtUtc: string }

export interface MovementRow { id: string; occurredAtUtc: string; locationId: string; locationName: string; productCode: string; productName: string; type: MovementType; quantity: number; balanceAfter: number; unitCost?: number; documentKind: string; documentId: string; documentNumber: string; byName: string }

export interface DocLine { productId: string; productCode: string; productName: string; quantity: number; received: number | null; unitCost?: number; systemQuantity: number | null; difference: number | null }

export interface Transfer {
  id: string; number: string; kind: "Loading" | "Transfer" | "Return"; status: TransferStatus; fromLocationId: string; fromName: string; toLocationId: string; toName: string;
  dispatchedByName: string; dispatchedAtUtc: string; receivedByName: string | null; receivedAtUtc: string | null; receiveNote: string | null; settledByName: string | null;
  value?: number; variance: number; notes: string | null; canReceive: boolean; canSettle: boolean; lines: DocLine[];
}

export interface StockRequest {
  id: string; number: string; status: RequestStatus; repId: string; repName: string; vanName: string; warehouseId: string; warehouseName: string; neededFor: string;
  createdAtUtc: string; notes: string | null; rejectReason: string | null; handledByName: string | null; handledAtUtc: string | null; transferId: string | null; value?: number; lines: DocLine[];
}

export interface StockCount {
  id: string; number: string; status: CountStatus; locationId: string; locationName: string; countedByName: string; countedAtUtc: string; reviewedByName: string | null;
  reviewedAtUtc: string | null; reviewNote: string | null; notes: string | null; differences: number; varianceValue?: number; canReview: boolean; lines: DocLine[];
}

export interface Overview {
  totalValue?: number; warehouseValue?: number; vanValue?: number; inTransit: number; inTransitValue?: number; pendingRequests: number; pendingCounts: number;
  pendingVariances: number; movementsToday: number; locations: LocationSummary[]; lowStock: { locationId: string; locationName: string; productName: string; quantity: number }[];
}

export interface MyVan { van: LocationSummary | null; stock: BalanceRow[]; incoming: Transfer[] }

export interface QtyLine { productId: string; quantity: number }

interface Page<T> { items: T[]; totalCount: number }

const qs = (params: Record<string, string | number | boolean | undefined | null>) =>
  Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== "").map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join("&");

export const inventoryApi = {
  overview: () => api.get<Overview>("/api/v1/inventory/overview"),
  locations: () => api.get<LocationSummary[]>("/api/v1/inventory/locations"),
  createLocation: (body: { kind: LocationKind; code: string; name: string; repId?: string | null; plateNumber?: string | null }) => api.post<string>("/api/v1/inventory/locations", body),
  balances: (locationId?: string) => api.get<BalanceRow[]>(`/api/v1/inventory/balances?${qs({ locationId })}`),
  movements: (q: { page: number; locationId?: string; type?: string; search?: string }) => api.get<Page<MovementRow>>(`/api/v1/inventory/movements?${qs({ pageSize: 25, ...q })}`),
  myVan: () => api.get<MyVan>("/api/v1/inventory/my-van"),

  requests: (status?: string) => api.get<StockRequest[]>(`/api/v1/inventory/requests?${qs({ status })}`),
  submitRequest: (lines: QtyLine[], notes?: string | null, neededFor?: string | null) => api.post<string>("/api/v1/inventory/requests", { lines, notes, neededFor }),
  cancelRequest: (id: string) => api.post<void>(`/api/v1/inventory/requests/${id}/cancel`),
  loadRequest: (id: string, lines: QtyLine[], notes?: string | null) => api.post<string>(`/api/v1/inventory/requests/${id}/load`, { lines, notes }),
  rejectRequest: (id: string, reason: string) => api.post<void>(`/api/v1/inventory/requests/${id}/reject`, { reason }),

  transfers: (status?: string) => api.get<Transfer[]>(`/api/v1/inventory/transfers?${qs({ status })}`),
  createTransfer: (body: { fromLocationId: string; toLocationId: string; lines: QtyLine[]; notes?: string | null }) => api.post<string>("/api/v1/inventory/transfers", body),
  receive: (id: string, lines: QtyLine[], note?: string | null) => api.post<TransferStatus>(`/api/v1/inventory/transfers/${id}/receive`, { lines, note }),
  settle: (id: string) => api.post<void>(`/api/v1/inventory/transfers/${id}/settle`),

  counts: (status?: string) => api.get<StockCount[]>(`/api/v1/inventory/counts?${qs({ status })}`),
  submitCount: (lines: QtyLine[], locationId?: string | null, notes?: string | null) => api.post<string>("/api/v1/inventory/counts", { lines, locationId, notes }),
  reviewCount: (id: string, approve: boolean, note?: string | null) => api.post<void>(`/api/v1/inventory/counts/${id}/review`, { approve, note }),
};

export const qty = (n: number | null | undefined) =>
  n == null ? "—" : `${n < 0 ? "\u200E" : ""}${n.toLocaleString("en-US", { maximumFractionDigits: 2 })}`;
