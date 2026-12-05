import { api } from "../../lib/api";

// أنواع قناة الموزعين والوكلاء (مطابقة لـ Distribution.Application في الخادم)

export type PartnerKind = "Distributor" | "Agent";
export type OrderStatus = "PendingApproval" | "Posted" | "Rejected" | "Cancelled";

export interface PartnerRow {
  id: string; code: string; name: string; kind: PartnerKind; territoryId: string | null; territoryName: string | null;
  tradeDiscountPercent: number; termDays: number; creditLimit: number; orders: number; purchases: number; returns: number; collected: number;
  balance: number; overdue: number; creditUsed: number; lastOrder: string | null; isActive: boolean;
}

export interface DistributionOverview {
  from: string; to: string; purchases: number; tradeDiscount: number; returns: number; collected: number; balance: number; overdue: number;
  pendingOrders: number; shippingCost: number; promotionCost: number; partners: PartnerRow[];
  daily: { date: string; purchases: number; collected: number }[];
}

export interface OrderRow {
  id: string; number: string | null; partnerId: string; partnerName: string; partnerKind: PartnerKind; orderDate: string; dueDate: string; status: OrderStatus;
  gross: number; tradeDiscount: number; net: number; total: number; paid: number; returned: number; balance: number; overdue: boolean; lines: number; recordedByName: string;
}

export interface OrderLineView {
  productId: string; code: string; name: string; category: string; unit: string; quantity: number; listPrice: number; gross: number; tradeDiscount: number;
  net: number; taxRate: number; tax: number; lineTotal: number; returnedQuantity: number;
}

export interface DocLink { id: string; number: string; date: string; amount: number; kind: string; detail: string | null }

// F3.13: حقول التكلفة والهامش وقيمة المخزون («?:») لا يرسلها الخادم لمن لا يملك catalog.cost.read؛ الشاشات تخفيها بـ useCanSeeCost.
export interface OrderDetail {
  id: string; number: string | null; partnerId: string; partnerCode: string; partnerName: string; partnerKind: PartnerKind; orderDate: string; dueDate: string;
  termDays: number; tradeDiscountPercent: number; status: OrderStatus; gross: number; tradeDiscount: number; net: number; tax: number; total: number;
  paid: number; returned: number; balance: number; exposure: number; recordedByName: string; decidedByName: string | null; decisionNote: string | null;
  notes: string | null; postedAtUtc: string | null; lines: OrderLineView[]; receipts: DocLink[]; returns: DocLink[]; shipments: DocLink[];
  /** صافي الربح المتوقع لحظة الإدخال (سالب = أُوقفت لأنها خاسرة). */
  expectedNetProfit?: number | null;
}

export interface ReceiptRow { id: string; number: string; partnerId: string; partnerName: string; date: string; amount: number; method: string; reference: string | null; orders: string; recordedByName: string }
export interface ReturnRow { id: string; number: string; partnerId: string; partnerName: string; orderId: string; orderNumber: string; date: string; total: number; reason: string; lines: number; soundLines: number }
export interface ShipmentRow { id: string; number: string; partnerId: string; partnerName: string; date: string; carrier: string; cost: number; orderNumbers: string; notes: string | null }
export interface CampaignRow { id: string; number: string; partnerId: string; partnerName: string; name: string; start: string; end: string; days: number; cost: number; description: string | null; state: string }
export interface ChannelDocuments { receipts: ReceiptRow[]; returns: ReturnRow[]; shipments: ShipmentRow[]; campaigns: CampaignRow[] }

export interface StatementLine { date: string; kind: string; documentId: string; number: string; description: string; debit: number; credit: number; balance: number }
export interface PartnerAccount {
  partnerId: string; code: string; name: string; kind: PartnerKind; tradeDiscountPercent: number; termDays: number; creditLimit: number; balance: number;
  overdue: number; available: number; averageDaysToPay: number; aging: { key: string; label: string; amount: number }[]; statement: StatementLine[];
  openOrders: OrderRow[]; warnings: string[];
}

export interface CatalogItem { productId: string; code: string; name: string; category: string; unit: string; price: number; taxRate: number; available: number }
export interface OrderCatalog {
  partnerId: string; partnerName: string; kind: PartnerKind; tradeDiscountPercent: number; termDays: number; creditLimit: number; openBalance: number;
  availableCredit: number; warehouseName: string | null; items: CatalogItem[]; tiers: { minQuantity: number; bonusPercent: number }[]; monthQuantity: number;
}

export interface OrderResult { id: string; number: string | null; status: OrderStatus; total: number; exposure: number; creditLimit: number }

/** بند في سلسلة ربح الطلبية المتوقعة (estimated: مقدَّر من تاريخ الشريك). */
export interface PreviewItem { key: string; name: string; amount: number; basis: string; estimated: boolean }
export interface OrderProfitPreview {
  grossSales: number; tradeDiscount: number; netSales: number; cogs: number; grossProfit: number; netProfit: number; netMargin: number;
  costs: PreviewItem[]; loss: boolean; summary: string;
}
export interface OrderPreview {
  profit?: OrderProfitPreview; total: number; openBalance: number; exposure: number; creditLimit: number; creditHold: boolean; needsApproval: boolean; reasons: string[];
}

interface Page<T> { items: T[]; totalCount: number; page: number; pageSize: number }

const qs = (f: object) => {
  const p = new URLSearchParams();
  Object.entries(f as Record<string, unknown>).forEach(([k, v]) => { if (v !== undefined && v !== "" && v !== null) p.set(k, String(v)); });
  return p.toString();
};

/** مفتاح عدم التكرار (NFR-12): إعادة الإرسال بعد انقطاع تعيد النتيجة نفسها بلا مستند ثانٍ. */
export const newKey = () => crypto.randomUUID();
const keyed = (key: string) => ({ "Idempotency-Key": key });

export const distributionApi = {
  overview: (from?: string, to?: string) => api.get<DistributionOverview>(`/api/v1/distribution/overview?${qs({ from, to })}`),
  catalog: (partnerId: string) => api.get<OrderCatalog>(`/api/v1/distribution/catalog/${partnerId}`),
  account: (partnerId: string) => api.get<PartnerAccount>(`/api/v1/distribution/partners/${partnerId}/account`),
  orders: (f: { page: number; pageSize: number; search?: string; partnerId?: string; status?: string; from?: string; to?: string }) =>
    api.get<Page<OrderRow>>(`/api/v1/distribution/orders?${qs(f)}`),
  order: (id: string) => api.get<OrderDetail>(`/api/v1/distribution/orders/${id}`),
  documents: (partnerId?: string) => api.get<ChannelDocuments>(`/api/v1/distribution/documents?${qs({ partnerId })}`),
  createOrder: (key: string, body: { partnerId: string; lines: { productId: string; quantity: number }[]; notes?: string }) =>
    api.post<OrderResult>("/api/v1/distribution/orders", body, keyed(key)),
  preview: (body: { partnerId: string; lines: { productId: string; quantity: number }[] }) => api.post<OrderPreview>("/api/v1/distribution/orders/preview", body),
  cancelOrder: (id: string) => api.post<void>(`/api/v1/distribution/orders/${id}/cancel`),
  receipt: (key: string, body: { partnerId: string; amount: number; method: string; reference?: string; allocations?: { orderId: string; amount: number }[] }) =>
    api.post<string>("/api/v1/distribution/receipts", body, keyed(key)),
  return: (key: string, body: { orderId: string; lines: { productId: string; quantity: number; sound: boolean }[]; reason: string }) =>
    api.post<string>("/api/v1/distribution/returns", body, keyed(key)),
  shipment: (key: string, body: { orderIds: string[]; date?: string; carrier: string; cost: number; notes?: string }) =>
    api.post<string>("/api/v1/distribution/shipments", body, keyed(key)),
  campaign: (key: string, body: { partnerId: string; name: string; start: string; end: string; cost: number; description?: string }) =>
    api.post<string>("/api/v1/distribution/campaigns", body, keyed(key)),
};

export const kindInfo: Record<PartnerKind, { label: string; tone: "violet" | "amber" }> = {
  Distributor: { label: "موزع", tone: "violet" },
  Agent: { label: "وكيل", tone: "amber" },
};

export const statusInfo: Record<OrderStatus, { label: string; tone: "green" | "amber" | "red" | "slate" }> = {
  Posted: { label: "مرحّلة", tone: "green" },
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Rejected: { label: "مرفوضة", tone: "red" },
  Cancelled: { label: "ملغاة", tone: "slate" },
};

export const methodLabel: Record<string, string> = { Cash: "نقداً", BankTransfer: "حوالة بنكية", Cheque: "شيك" };
