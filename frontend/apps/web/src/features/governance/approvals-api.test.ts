import { afterEach, describe, expect, it, vi } from "vitest";
import { setSession } from "../../lib/api";
import { approvalsApi, decisionMessage, EXECUTION_WATCH_MS, outcomeInfo, stepLabels, watchingExecution, type DecisionResult } from "./approvals-api";

const result = (over: Partial<DecisionResult>): DecisionResult => ({ requestId: "r", status: "Approved", currentLevel: 1, requiredLevel: 1, final: true, execution: "Pending", ...over });

/**
 * F2.11 (من F2.2): الاعتماد قرار والتنفيذ أثر يليه في الخلفية. فلا تقول الواجهة «نُفّذ» لحظة القرار، وتعرض المعتمد بتنفيذه،
 * وتعذّر التنفيذ أياً كان القرار.
 */
describe("الاعتمادات: القرار ثم التنفيذ", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    setSession(null);
  });

  it("خلاصة الطلب المحسوم بتنفيذ أثره", () => {
    expect(outcomeInfo({ status: "Approved", execution: "Executed" }).label).toBe("منفّذ");
    expect(outcomeInfo({ status: "Approved", execution: "Pending" }).label).toBe("معتمد، يُنفَّذ");
    expect(outcomeInfo({ status: "Rejected", execution: "Failed" })).toEqual({ label: "تعذّر التنفيذ", tone: "red" });
    expect(outcomeInfo({ status: "Rejected", execution: "Executed" }).label).toBe("مرفوض");
    expect(outcomeInfo({ status: "Cancelled", execution: "None" }).label).toBe("ملغى");
  });

  it("رسالة الاعتماد النهائي لا تدّعي التنفيذ قبل وقوعه", () => {
    expect(decisionMessage(result({}), "Approve")).toBe("اعتُمد الطلب، ويُطبَّق أثره على المستند خلال ثوانٍ");
    expect(decisionMessage(result({ final: false, currentLevel: 2 }), "Approve")).toBe("اعتمدتَ مستواك، وأُحيل إلى مدير المبيعات");
    expect(stepLabels.Executed).toBe("تنفيذ الأثر");
    expect(stepLabels.ExecutionFailed).toBe("تعذّر التنفيذ");
  });

  it("تُتابَع القائمة بسرعة ما دام أثرُ قرارٍ حديث يُطبَّق، لا ما علِق بعده", () => {
    const now = Date.parse("2026-12-04T12:00:00Z");
    const ago = (ms: number) => new Date(now - ms).toISOString();
    expect(watchingExecution([{ execution: "Pending", decidedAtUtc: ago(5_000) }], now)).toBe(true);
    expect(watchingExecution([{ execution: "Pending", decidedAtUtc: ago(EXECUTION_WATCH_MS + 1_000) }], now)).toBe(false);
    expect(watchingExecution([{ execution: "Executed", decidedAtUtc: ago(5_000) }, { execution: "None", decidedAtUtc: null }], now)).toBe(false);
    expect(watchingExecution(undefined, now)).toBe(false);
  });

  it("القرار يُرسل إلى نقطته في العقد، والملاحظة الغائبة null", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify(result({})), { status: 200, headers: { "Content-Type": "application/json" } }));
    vi.stubGlobal("fetch", fetchMock);

    await approvalsApi.decide("a1", "Approve");

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect([init.method, url, JSON.parse(init.body as string)]).toEqual(["POST", "/api/v1/gov/approvals/a1/decide", { decision: "Approve", note: null }]);
  });
});
