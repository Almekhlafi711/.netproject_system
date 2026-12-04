import {
  getGovApprovals, getGovApprovalsStats, postGovApprovalsByIdDecide,
  type ApprovalCard as ApprovalCardDto, type ApprovalPage as ApprovalPageDto, type ApprovalStats, type ApprovalStepView, type ApprovalTypeCount,
  type DecisionResult as DecisionResultDto,
} from "@smartrep/api-client";

// مركز الاعتمادات على العميل المولَّد من العقد (F2.11). يُضيَّق هنا ما يصفه العقد نصاً وهو قائمة محددة: حالة الطلب، وحالة
// تنفيذ أثره بعد القرار (F2.2، الحالة 3.8.3: الاعتماد قرار والتنفيذ أثر يليه في الوحدة صاحبة المستند).

export type ApprovalBox = "Mine" | "Pending" | "Requested" | "History";
export type ApprovalDecision = "Approve" | "Reject" | "Return";
export type ApprovalStatus = "Pending" | "Approved" | "Rejected" | "Returned" | "Cancelled";
export type ApprovalExecution = "None" | "Pending" | "Executed" | "Failed";

export type ApprovalStep = ApprovalStepView;
export type ApprovalCard = Omit<ApprovalCardDto, "status" | "execution"> & { status: ApprovalStatus; execution: ApprovalExecution };
export type DecisionResult = Omit<DecisionResultDto, "execution"> & { execution: ApprovalExecution };
export type ApprovalPage = Omit<ApprovalPageDto, "items"> & { items: ApprovalCard[] };
export type { ApprovalStats, ApprovalTypeCount };

/**
 * الصندوق صفحات من الخادم (F2.12، قرار بوابة سبرنت 2): يُصفّى بالنوع ويُعدّ هناك على كل ما في النطاق، لا على أول 150
 * طلباً. ومع الصفحة عدد كل نوع في الصندوق كله، فتبقى أزرار التصفية صحيحة أياً كانت الصفحة.
 */
export const APPROVALS_PAGE_SIZE = 50;

export const approvalsApi = {
  list: (box: ApprovalBox, type: string | null, page: number) =>
    getGovApprovals({ box, type: type ?? undefined, page, pageSize: APPROVALS_PAGE_SIZE }) as Promise<ApprovalPage>,
  stats: () => getGovApprovalsStats(),
  decide: (id: string, decision: ApprovalDecision, note?: string | null) =>
    postGovApprovalsByIdDecide(id, { decision, note: note ?? null }) as Promise<DecisionResult>,
};

export const levelNames = ["المشرف الميداني", "مدير المبيعات", "الإدارة العليا"];

type Tone = "amber" | "green" | "red" | "slate" | "blue";

export const statusInfo: Record<ApprovalStatus, { label: string; tone: Tone }> = {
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
  Executed: "تنفيذ الأثر",
  ExecutionFailed: "تعذّر التنفيذ",
};

/** تنفيذ أثر القرار في المستند: يُطبَّق في الخلفية بعد القرار بثوانٍ، أو يتعذر فيبقى القرار ويُعرض سببه. */
export const executionInfo: Record<Exclude<ApprovalExecution, "None">, { label: string; tone: Tone }> = {
  Pending: { label: "يُنفَّذ أثره", tone: "blue" },
  Executed: { label: "منفّذ", tone: "green" },
  Failed: { label: "تعذّر التنفيذ", tone: "red" },
};

/**
 * هل تُتابَع القائمة كل ثلاث ثوانٍ: أثرٌ قيد التطبيق لقرار صدر قبل أقل من دقيقتين (محاولات الـ Outbox الخمس تنتهي في نحو
 * نصف دقيقة). وما بقي «يُنفَّذ» بعدها علِق باستثناء استنفد محاولاته وينتظر تدخلاً يدوياً، فلا يُبقي الشاشة تسأل بلا نهاية.
 */
export const EXECUTION_WATCH_MS = 120_000;
export function watchingExecution(cards: readonly Pick<ApprovalCard, "execution" | "decidedAtUtc">[] | undefined, now = Date.now()) {
  return cards?.some((c) => c.execution === "Pending" && c.decidedAtUtc !== null && now - Date.parse(c.decidedAtUtc) < EXECUTION_WATCH_MS) ?? false;
}

/**
 * أزرار تصفية الصندوق بالنوع من عدّ الخادم: «الكل» مجموعها، والنوع المختار يبقى ظاهراً ولو خلا منه الصندوق (بعد قرار
 * أو تبديل الصندوق) فيُرى المرشح ويُلغى.
 */
export function typeChips(byType: readonly ApprovalTypeCount[] | undefined, selected: string | null) {
  const counts = [...(byType ?? [])];
  if (selected && !counts.some((t) => t.type === selected)) counts.push({ type: selected, count: 0 });
  return { all: counts.reduce((n, t) => n + t.count, 0), counts };
}

/** عدد صفحات الصندوق، وصفحة واحدة على الأقل. */
export const pageCount = (p: Pick<ApprovalPage, "totalCount" | "pageSize"> | undefined) => (p && p.pageSize > 0 ? Math.max(1, Math.ceil(p.totalCount / p.pageSize)) : 1);

/** خلاصة الطلب المحسوم في سطر: المعتمد يُعرض بتنفيذه («منفّذ»)، وتعذّر التنفيذ يظهر أياً كان القرار. */
export function outcomeInfo(c: Pick<ApprovalCard, "status" | "execution">): { label: string; tone: Tone } {
  if (c.execution === "Failed") return executionInfo.Failed;
  if (c.status === "Approved" && c.execution !== "None") return c.execution === "Executed" ? executionInfo.Executed : { label: "معتمد، يُنفَّذ", tone: "blue" };
  return statusInfo[c.status];
}

/** رسالة القرار للمستخدم: نهائي أم أُحيل للمستوى التالي. */
export function decisionMessage(r: DecisionResult, decision: ApprovalDecision) {
  if (decision === "Reject") return "رُفض الطلب وأُبلغ صاحبه";
  if (decision === "Return") return "أُعيد الطلب لصاحبه للتعديل";
  if (!r.final) return `اعتمدتَ مستواك، وأُحيل إلى ${levelNames[r.currentLevel - 1]}`;
  return r.execution === "Pending" ? "اعتُمد الطلب، ويُطبَّق أثره على المستند خلال ثوانٍ" : "اعتُمد الطلب";
}
