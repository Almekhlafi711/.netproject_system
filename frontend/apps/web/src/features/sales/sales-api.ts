import { api } from "../../lib/api";
import { fmtNumber, fmtMoney } from "../../lib/format";

// أنواع واجهة المبيعات (مطابقة لـ Sales.Application في الخادم)

export type PaymentType = "Cash" | "Credit";
export type InvoiceStatus = "PendingApproval" | "Posted" | "Rejected" | "Cancelled";
export type PaymentMethod = "Cash" | "Cheque" | "BankTransfer";
export type ReturnStatus = "PendingApproval" | "Posted" | "Rejected";
export type ItemCondition = "Sound" | "Damaged";
export type Settlement = "Open" | "Overdue" | "Paid";
type Tone = "amber" | "green" | "red" | "slate" | "blue" | "violet";

export const invoiceStatusInfo: Record<InvoiceStatus, { label: string; tone: Tone }> = {
  Posted: { label: "مرحّلة", tone: "green" },
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Rejected: { label: "مرفوضة", tone: "red" },
  Cancelled: { label: "ملغاة", tone: "slate" },
};

export const paymentInfo: Record<PaymentType, { label: string; tone: Tone }> = {
  Cash: { label: "نقدي", tone: "blue" },
  Credit: { label: "آجل", tone: "violet" },
};

export const methodInfo: Record<PaymentMethod, { label: string }> = {
  Cash: { label: "نقداً" },
  Cheque: { label: "شيك" },
  BankTransfer: { label: "حوالة بنكية" },
};

export const returnStatusInfo: Record<ReturnStatus, { label: string; tone: Tone }> = {
  PendingApproval: { label: "بانتظار الاعتماد", tone: "amber" },
  Posted: { label: "مرحّل", tone: "green" },
  Rejected: { label: "مرفوض", tone: "red" },
};

/** أسباب الاعتماد تصل نصاً مثل "CreditLimit, Discount" (تعداد Flags). */
export const reasonsOf = (reasons: string | null | undefined) => ({
  credit: !!reasons?.includes("CreditLimit"),
  discount: !!reasons?.includes("Discount"),
});

// المبالغ بالريال: بلا كسور عادةً، وتظهر الكسور إن وُجدت فعلاً فلا يختلف المعروض عن المستحق
export const money = (n: number | null | undefined) => fmtNumber(n, 2);
/** رقم ملخّص (بطاقات المؤشرات والإجماليات): لأقرب ريال كما في التقارير. */
export const sum = fmtMoney;
export const qty = (n: number | null | undefined) => fmtNumber(n, 2);
export const pct = (n: number | null | undefined) => (n == null ? "—" : `${fmtNumber(n, 1)}%`);

/** مفتاح عدم التكرار (NFR-12): واحد لكل محاولة ترحيل، ويبقى نفسه عند إعادة الإرسال. */
export const newIdempotencyKey = () => crypto.randomUUID();

/**
 * هوية المستند (F7.1): تُولَّد مرة لكل فاتورة أو سند أو مرتجع، وتبقى ثابتة مع كل إعادة إرسال وإن تغيّر مفتاح الطلب، فلا يُنشأ
 * المستند مرتين. تتجدد فقط بعد نجاحه أو بدء مستند آخر؛ وإن عُدّل المحتوى بعد إرسال غامض النتيجة رفضه الخادم بدل تكراره.
 */
export const newDocumentId = () => crypto.randomUUID();
const keyed = (key: string) => ({ "Idempotency-Key": key });

// ---------- البيع ----------

export interface SellRule { name: string; minQuantity: number; percent: number }
export interface SellItem {
  productId: string; code: string; name: string; category: string; unit: string; packSize: number; price: number; minPrice: number; taxRate: number;
  vanQuantity: number; maxDiscountPercent: number; rules: SellRule[];
}
export interface SellCustomer {
  id: string; code: string; name: string; segment: string; phone: string | null; address: string | null; creditLimit: number; paymentTermDays: number;
  balance: number; available: number; overdue: number; openInvoices: number; priceListName: string | null;
  /** البيع الآجل مجمَّد بتوصية معتمدة (FR-31). */
  creditHold: boolean; creditHoldReason: string | null;
}
export interface SellCatalog { customer: SellCustomer; repMaxDiscount: number; hasOpenTrip: boolean; visitMatches: boolean; visitStartedAtUtc: string | null; items: SellItem[] }

export interface SaleLine { productId: string; quantity: number; discountPercent: number }
// F3.13: حقول التكلفة والهامش وقيمة المخزون («?:») لا يرسلها الخادم لمن لا يملك catalog.cost.read؛ الشاشات تخفيها بـ useCanSeeCost.
export interface QuoteLine {
  productId: string; code: string; name: string; unit: string; quantity: number; listPrice: number; minPrice: number; autoDiscountPercent: number;
  autoRuleName: string | null; manualDiscountPercent: number; discountPercent: number; unitPrice: number; netAmount: number; taxAmount: number;
  lineTotal: number; available: number; shortage: boolean; belowMinPrice: boolean; exceedsDiscount: boolean; margin?: number;
}
export interface InvoiceQuote {
  lines: QuoteLine[]; gross: number; discount: number; net: number; tax: number; total: number; cost?: number; margin?: number; creditLimit: number;
  openBalance: number; balanceAfter: number; exceedsCredit: boolean; exceedsDiscount: boolean; requiresApproval: boolean; blocking: string[];
}
/** نتيجة القرار من محرك الاعتماد: نهائي (نُفّذ الأثر) أو أُحيل للمستوى التالي. */
export interface EngineDecision { requestId: string; status: string; currentLevel: number; requiredLevel: number; final: boolean }

const levelName = ["المشرف الميداني", "مدير المبيعات", "الإدارة العليا"];
export const decisionText = (d: EngineDecision, done: string) => (d.final ? done : `اعتمدتَ مستواك، وأُحيل إلى ${levelName[d.currentLevel - 1]}`);

export interface InvoiceResult { id: string; number: string | null; status: InvoiceStatus; reasons: string; receiptId: string | null }

export interface DocRef { kind: "Invoice" | "Receipt"; id: string; number: string | null; customerName: string; amount: number; status: string; atUtc: string; balance: number; paymentType: "Cash" | "Credit" | null }
export interface MySalesDay {
  hasOpenTrip: boolean; visitCustomerId: string | null; visitCustomerName: string | null; visitStartedAtUtc: string | null; invoices: number; sales: number;
  cashSales: number; creditSales: number; collected: number; cashInHand: number; pending: number; margin?: number; recent: DocRef[];
  /** صافي مبيعات اليوم قبل الضريبة (أساس الهدف) والهدف اليومي العادل (المتبقي من هدف الشهر ÷ أيام العمل الباقية). */
  netSales: number; dailyTarget: number; monthSales: number; monthTarget: number; workDaysLeft: number;
  /** المستحق للتحصيل حتى اليوم (هدف التحصيل) وعدد العملاء المتأخرين وعملاؤه النشطون (60 يوماً). */
  dueToCollect: number; overdueCustomers: number; customers: number;
}

// ---------- الفواتير ----------

export interface InvoiceRow {
  id: string; number: string | null; status: InvoiceStatus; paymentType: PaymentType; invoiceDate: string; dueDate: string; customerId: string;
  customerCode: string; customerName: string; repId: string; repName: string; linesCount: number; total: number; paid: number; returned: number;
  balance: number; overdue: boolean; approvalReasons: string; margin?: number; createdAtUtc: string;
}
export interface InvoiceList { items: InvoiceRow[]; page: number; pageSize: number; totalCount: number; sumTotal: number; sumBalance: number; sumOverdue: number }

export interface InvoiceLineView {
  productId: string; code: string; name: string; unit: string; quantity: number; listPrice: number; autoDiscountPercent: number; autoRuleName: string | null;
  manualDiscountPercent: number; discountPercent: number; unitPrice: number; netAmount: number; taxRate: number; taxAmount: number; lineTotal: number;
  unitCost?: number; costAmount?: number; returnedQuantity: number; unitGross: number;
}
export interface InvoiceDetail {
  id: string; number: string | null; status: InvoiceStatus; paymentType: PaymentType; approvalReasons: string; invoiceDate: string; dueDate: string;
  postedAtUtc: string | null; createdAtUtc: string; customerId: string; customerCode: string; customerName: string; customerPhone: string | null;
  customerAddress: string | null; customerTaxNumber: string | null; repId: string; repName: string; branchName: string; priceListName: string | null;
  linkedToVisit: boolean; gross: number; discount: number; net: number; tax: number; total: number; cost?: number; paid: number; returned: number;
  balance: number; overdue: boolean; creditLimitAtSale: number; openBalanceAtSale: number; repMaxDiscountAtSale: number; decidedByName: string | null;
  decidedAtUtc: string | null; decisionNote: string | null; notes: string | null; isMigrated: boolean; lines: InvoiceLineView[];
  payments: { receiptId: string; number: string; date: string; method: PaymentMethod; amount: number; isAutomatic: boolean }[];
  returns: { id: string; number: string | null; status: ReturnStatus; total: number; requestedAtUtc: string }[];
  canApprove: boolean; canCancel: boolean; canReturn: boolean; canCollect: boolean;
  /** ما خُصم من رصيدها بإشعارات دائنة، وإشعاراتها، وهل يصدر عليها إشعار وحدّه. */
  credited: number; creditNotes: InvoiceCreditNote[]; canCreditNote: boolean; creditable: number;
}

export interface InvoiceCreditNote { id: string; number: string; date: string; amount: number; appliedToInvoice: number; reason: string; fromReturn: boolean; issuedByName: string | null }

export interface CreditNoteResult { id: string; number: string; amount: number; appliedToInvoice: number; customerCredit: number; invoiceBalance: number }

export interface CreditNoteRow {
  id: string; number: string; date: string; invoiceId: string; invoiceNumber: string; customerId: string; customerCode: string; customerName: string;
  amount: number; appliedToInvoice: number; customerCredit: number; reason: string; source: "Adjustment" | "Return"; issuedByName: string | null;
}
export interface PendingInvoice {
  id: string; customerId: string; customerCode: string; customerName: string; repId: string; repName: string; paymentType: PaymentType; reasons: string;
  total: number; margin?: number; creditLimit: number; openBalance: number; repMaxDiscount: number; maxManualDiscount: number; linesCount: number;
  createdAtUtc: string; canDecide: boolean;
}

// ---------- التحصيل والذمم ----------

export interface ReceiptRow {
  id: string; number: string; receiptDate: string; receivedAtUtc: string; customerId: string; customerCode: string; customerName: string; repName: string;
  amount: number; method: PaymentMethod; reference: string | null; isAutomatic: boolean; invoices: number;
}
export interface ReceiptList { items: ReceiptRow[]; page: number; pageSize: number; totalCount: number; sumAmount: number; sumCash: number }
export interface ReceiptDetail {
  id: string; number: string; receiptDate: string; receivedAtUtc: string; customerId: string; customerCode: string; customerName: string;
  customerPhone: string | null; repName: string; branchName: string; amount: number; method: PaymentMethod; reference: string | null; isAutomatic: boolean;
  notes: string | null; customerBalanceNow: number;
  allocations: { invoiceId: string; invoiceNumber: string; invoiceDate: string; invoiceTotal: number; amount: number; balanceNow: number }[];
}
export interface OpenInvoice { id: string; number: string; invoiceDate: string; dueDate: string; total: number; paid: number; balance: number; daysOverdue: number }
export interface CustomerOpenItems { customerId: string; customerName: string; creditLimit: number; balance: number; credits: number; invoices: OpenInvoice[] }

export interface Aging { current: number; days1To30: number; days31To60: number; days61To90: number; over90: number; total: number; overdue: number }
export interface StatementEntry { date: string; kind: "Invoice" | "Receipt" | "Return"; documentId: string; number: string; description: string; debit: number; credit: number; balance: number; dueDate: string | null }
export interface CustomerStatement {
  customerId: string; code: string; name: string; phone: string | null; address: string | null; creditLimit: number; paymentTermDays: number;
  repName: string | null; from: string; to: string; opening: number; totalDebit: number; totalCredit: number; closing: number; aging: Aging; entries: StatementEntry[];
}
export interface ReceivableRow {
  customerId: string; code: string; name: string; repName: string; creditLimit: number; balance: number; current: number; days1To30: number;
  days31To60: number; days61To90: number; over90: number; openInvoices: number; maxDaysOverdue: number; lastReceipt: string | null; utilization: number;
}
export interface ReceivablesReport { totals: Aging; customers: number; overdueCustomers: number; overLimit: number; rows: ReceivableRow[] }

// ---------- المرتجعات ----------

export interface ReturnLineView { productId: string; code: string; name: string; unit: string; quantity: number; condition: ItemCondition; unitPrice: number; amount: number; costAmount?: number }
export interface ReturnRow {
  id: string; number: string | null; status: ReturnStatus; invoiceId: string; invoiceNumber: string; customerId: string; customerName: string; repName: string;
  reason: string; total: number; costAmount?: number; soundAmount: number; damagedAmount: number; requestedAtUtc: string; decidedByName: string | null;
  decidedAtUtc: string | null; decisionNote: string | null; appliedToInvoice: number; creditNoteAmount: number; canDecide: boolean; lines: ReturnLineView[];
}

// ---------- اللوحة ----------

export interface RankRow { id: string; name: string; sales: number; margin?: number; count: number; quantity: number }
export interface SalesOverview {
  from: string; to: string; sales: number; previousSales: number; invoices: number; averageInvoice: number; cashSales: number; creditSales: number;
  collected: number; returns: number; margin?: number; marginPercent?: number; receivables: number; overdue: number; overdueCustomers: number;
  pendingInvoices: number; pendingReturns: number; daily: { date: string; sales: number; collected: number; invoices: number }[];
  topReps: RankRow[]; topProducts: RankRow[]; topCustomers: RankRow[]; categories: { category: string; sales: number; margin?: number }[];
}

interface Page<T> { items: T[]; totalCount: number }
export type { Page };

const qs = (params: Record<string, string | number | boolean | undefined | null>) =>
  Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== "").map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join("&");

export const salesApi = {
  overview: (from?: string, to?: string) => api.get<SalesOverview>(`/api/v1/sales/overview?${qs({ from, to })}`),
  myDay: () => api.get<MySalesDay>("/api/v1/sales/me/today"),
  sellCatalog: (customerId: string) => api.get<SellCatalog>(`/api/v1/sales/sell-catalog/${customerId}`),
  quote: (customerId: string, paymentType: PaymentType, lines: SaleLine[]) => api.post<InvoiceQuote>("/api/v1/sales/quote", { customerId, paymentType, lines }),

  invoices: (q: { page: number; search?: string; status?: string; payment?: string; settlement?: string; customerId?: string; repId?: string; from?: string; to?: string }) =>
    api.get<InvoiceList>(`/api/v1/sales/invoices?${qs({ pageSize: 20, ...q })}`),
  pendingInvoices: () => api.get<PendingInvoice[]>("/api/v1/sales/invoices/pending"),
  invoice: (id: string) => api.get<InvoiceDetail>(`/api/v1/sales/invoices/${id}`),
  createInvoice: (body: { documentId: string; customerId: string; paymentType: PaymentType; lines: SaleLine[]; notes?: string | null }, key: string) =>
    api.post<InvoiceResult>("/api/v1/sales/invoices", body, keyed(key)),
  approveInvoice: (id: string, note?: string | null) => api.post<EngineDecision>(`/api/v1/sales/invoices/${id}/approve`, { note }),
  rejectInvoice: (id: string, reason: string) => api.post<EngineDecision>(`/api/v1/sales/invoices/${id}/reject`, { reason }),
  cancelInvoice: (id: string) => api.post<void>(`/api/v1/sales/invoices/${id}/cancel`),
  issueCreditNote: (invoiceId: string, body: { amount: number; reason: string }) => api.post<CreditNoteResult>(`/api/v1/sales/invoices/${invoiceId}/credit-notes`, body),

  receipts: (q: { page: number; search?: string; method?: string; customerId?: string; includeAutomatic?: boolean; from?: string; to?: string }) =>
    api.get<ReceiptList>(`/api/v1/sales/receipts?${qs({ pageSize: 20, ...q })}`),
  receipt: (id: string) => api.get<ReceiptDetail>(`/api/v1/sales/receipts/${id}`),
  createReceipt: (body: { documentId: string; customerId: string; amount: number; method: PaymentMethod; reference?: string | null; allocations?: { invoiceId: string; amount: number }[]; notes?: string | null }, key: string) =>
    api.post<{ id: string; number: string }>("/api/v1/sales/receipts", body, keyed(key)),
  openInvoices: (customerId: string) => api.get<CustomerOpenItems>(`/api/v1/sales/customers/${customerId}/open-invoices`),
  statement: (customerId: string, from?: string, to?: string) => api.get<CustomerStatement>(`/api/v1/sales/customers/${customerId}/statement?${qs({ from, to })}`),
  receivables: (search?: string, onlyOverdue?: boolean) => api.get<ReceivablesReport>(`/api/v1/sales/receivables?${qs({ search, onlyOverdue })}`),

  returns: (status?: string, invoiceId?: string) => api.get<ReturnRow[]>(`/api/v1/sales/returns?${qs({ status, invoiceId })}`),
  createReturn: (body: { documentId: string; invoiceId: string; reason: string; lines: { productId: string; quantity: number; condition: ItemCondition }[] }, key: string) =>
    api.post<string>("/api/v1/sales/returns", body, keyed(key)),
  approveReturn: (id: string, note?: string | null) => api.post<EngineDecision>(`/api/v1/sales/returns/${id}/approve`, { note }),
  rejectReturn: (id: string, reason: string) => api.post<EngineDecision>(`/api/v1/sales/returns/${id}/reject`, { reason }),
};
