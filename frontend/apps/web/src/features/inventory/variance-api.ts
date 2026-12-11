import {
  getInventoryVariances, getInventoryVariancesById, postInventoryTransfersByIdReceive, postInventoryVariancesByIdRetrySettlement,
  postInventoryVariancesByIdStatement,
  type TransferReceiptResult, type VarianceDetail as VarianceDetailDto, type VarianceLineResponse, type VarianceSummary as VarianceSummaryDto,
} from "@smartrep/api-client";

// فرق الاستلام (F5.5، F5.11) على العميل المولَّد من العقد. الحالة واقعة مسجلة مستقلة عن التحويل: لها عهدة ومتابعة وطرف
// تُسمع إفادته وقرار مستقل، ومكان البضاعة وحالتها منفصلان عن المسؤولية (D5.7). يُضيَّق هنا ما يصفه العقد نصاً.

export type VarianceStatus = "AutoSettled" | "AwaitingStatement" | "AwaitingApproval" | "Settled" | "SettlementFailed" | "SentToRecount";
export type StatementStatus = "NotRequested" | "Requested" | "Confirmed" | "Contested" | "NoResponse";
export type ShortageReason = "ShortDispatched" | "Damaged" | "Lost";
export type VarianceReason = ShortageReason | "OverDispatched";
type Tone = "amber" | "green" | "red" | "blue" | "violet" | "slate";

export type VarianceSummary = Omit<VarianceSummaryDto, "status" | "statementStatus"> & { status: VarianceStatus; statementStatus: StatementStatus };
export type VarianceLine = VarianceLineResponse;
export type VarianceDetail = Omit<VarianceDetailDto, "summary"> & { summary: VarianceSummary };

export const varianceStatusInfo: Record<VarianceStatus, { label: string; tone: Tone }> = {
  AwaitingStatement: { label: "بانتظار إفادة المرسل", tone: "amber" },
  AwaitingApproval: { label: "بانتظار الاعتماد", tone: "blue" },
  SettlementFailed: { label: "تعذّر التنفيذ", tone: "red" },
  SentToRecount: { label: "أُعيد للعدّ", tone: "violet" },
  Settled: { label: "مسوّى بقرار", tone: "green" },
  AutoSettled: { label: "مسوّى آلياً (ضمن التسامح)", tone: "slate" },
};

export const statementInfo: Record<StatementStatus, { label: string; tone: Tone }> = {
  NotRequested: { label: "لم تُطلب", tone: "slate" },
  Requested: { label: "مطلوبة", tone: "amber" },
  Confirmed: { label: "أكّد المرسل", tone: "green" },
  Contested: { label: "اعترض المرسل", tone: "red" },
  NoResponse: { label: "لم يرد (ليس موافقة)", tone: "red" },
};

/** أسباب النقص التي يختارها المستلم لكل سطر. السبب ادعاء منه يُسمع فيه المرسل، لا حكم بالمسؤولية. */
export const shortageReasons: Record<ShortageReason, { label: string; hint: string }> = {
  ShortDispatched: { label: "نقص في الصرف", hint: "لم تُحمَّل الكمية كاملة من المصدر" },
  Damaged: { label: "تالف", hint: "وصل تالفاً؛ يبقى عندك معزولاً لا يُباع" },
  Lost: { label: "مفقود", hint: "لم يصل ولا يُعرف مكانه" },
};

export const reasonLabels: Record<string, string> = { ...Object.fromEntries(Object.entries(shortageReasons).map(([k, v]) => [k, v.label])), OverDispatched: "زيادة في الصرف" };
export const placeLabels: Record<string, string> = { Unknown: "غير معروف", Source: "في المصدر", Destination: "في الوجهة" };
export const conditionLabels: Record<string, string> = { Unverified: "لم يُتحقق منها", Damaged: "تالفة معزولة", Missing: "مفقودة", Sound: "سليمة معلّقة (لا تُباع)" };
export const claimedLabels: Record<string, string> = { Sender: "المرسل", Undetermined: "غير محدد (الطريق)" };
export const attributionLabels: Record<string, string> = {
  None: "لم تُنسب بعد", TransferVariance: "موقع «فروق التحويل»", SourceToDestination: "من المصدر إلى الوجهة", Destination: "إثبات في الوجهة",
};
export const followUpLabels: Record<string, string> = { None: "لا إجراء", Sender: "المرسل (إفادته)", Approver: "المعتمد", Receiver: "المستلم (إعادة العدّ)" };
export const responsibilityLabels: Record<string, string> = { Undetermined: "غير محسومة", Determined: "محسومة بالقرار" };

/** ما ينتظر إجراءً: يُعرض أولاً في الشاشة. */
export const openStatuses: VarianceStatus[] = ["AwaitingStatement", "AwaitingApproval", "SettlementFailed"];

/** تقييم التسامح كما حفظه الخادم: قيم السياسات وإصدارها، وحساب كل صنف، وأسباب المنع. القيم غائبة عمّن لا يرى التكلفة. */
export interface ToleranceView {
  blockers: string[];
  eligible: boolean;
  lines: { productName: string; percent: number; withinPercent: boolean; withinValue: boolean; value?: number }[];
  documentValue?: number;
}

export const blockerLabels: Record<string, string> = {
  Overage: "في المستند زيادة (لا تسوية آلية للزيادة)",
  ReasonNotEligible: "نقص بسبب غير «تالف» أو «مفقود»",
  UnknownCost: "تكلفة صنف غير معروفة",
  Disputed: "جولة بعد رفض: الفرق متنازع عليه",
  LinePercent: "نسبة صنف فوق الحد",
  LineValue: "قيمة صنف فوق الحد",
  DocumentValue: "قيمة المستند فوق سقفه",
  DailyValue: "يتجاوز السقف اليومي للتسويات الآلية",
};

export function parseEvaluation(json: string | null | undefined): ToleranceView | null {
  if (!json) return null;
  try {
    const e = JSON.parse(json) as { Blockers?: string[]; DailyUsedBefore?: number | null; DocumentValue?: number; Lines?: { ProductName: string; Percent: number; WithinPercent: boolean; WithinValue: boolean; Value?: number }[] };
    const blockers = e.Blockers ?? [];
    return {
      blockers,
      eligible: blockers.length === 0 && e.DailyUsedBefore !== undefined && e.DailyUsedBefore !== null,
      documentValue: e.DocumentValue,
      lines: (e.Lines ?? []).map((l) => ({ productName: l.ProductName, percent: l.Percent, withinPercent: l.WithinPercent, withinValue: l.WithinValue, value: l.Value })),
    };
  } catch {
    return null;
  }
}

/** سطر في نافذة الاستلام: المرسل، والمعدود فعلاً، وسبب النقص إن نقص. */
export interface ReceiptLine { productId: string; code: string; name: string; sent: number; counted: number; reason: ShortageReason | null }

/**
 * فحص الاستلام قبل إرساله، بنطاق هذا التحويل وحده (الفرق = المعدود − المرسل): لا مقاصة بين الأصناف، وكل سطر ناقص يلزمه
 * سبب، والزيادة تُبلَّغ كاملة وتبقى معلّقة لا تُباع. وفي إعادة العدّ لا ينزل العدّ عما دخل في جولة سابقة.
 */
export function checkReceipt(lines: ReceiptLine[], entered: Record<string, number> = {}) {
  const shortage = lines.filter((l) => l.counted < l.sent);
  const overage = lines.filter((l) => l.counted > l.sent);
  const missingReason = shortage.filter((l) => !l.reason).map((l) => l.productId);
  const belowEntered = lines.filter((l) => l.counted < (entered[l.productId] ?? 0)).map((l) => l.productId);
  return { shortage, overage, missingReason, belowEntered, matched: shortage.length === 0 && overage.length === 0, valid: missingReason.length === 0 && belowEntered.length === 0 };
}

export function receiptMessage(r: Pick<TransferReceiptResult, "status" | "varianceStatus">): [string, string] {
  if (r.status === "Received") return ["استُلم مطابقاً ✓", "دخلت الكميات رصيدك."];
  if (r.varianceStatus === "AutoSettled") return ["استُلم وسُوّي الفرق آلياً", "الفرق ضمن حدود التسامح المعتمدة، وسُجّل باسم النظام بحركته ومسؤوليته."];
  return ["استُلم بفرق", "دخل رصيدك ما وصل مطابقاً للسند. الفرق مسجّل، ويُطلب فيه رد المرسل ثم يعتمده معتمد مستقل."];
}

export const varianceApi = {
  receive: (id: string, lines: ReceiptLine[], note?: string | null) =>
    postInventoryTransfersByIdReceive(id, {
      lines: lines.map((l) => ({ productId: l.productId, quantity: l.counted, reason: l.counted < l.sent ? l.reason : null })),
      note: note || null,
    }),
  list: (status?: VarianceStatus) => getInventoryVariances(status ? { status } : undefined) as Promise<VarianceSummary[]>,
  get: (id: string) => getInventoryVariancesById(id) as Promise<VarianceDetail>,
  statement: (id: string, confirm: boolean, note?: string | null) => postInventoryVariancesByIdStatement(id, { confirm, note: note || null }),
  retry: (id: string) => postInventoryVariancesByIdRetrySettlement(id),
};
