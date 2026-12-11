import { describe, expect, it } from "vitest";
import { StatementStatus as StatementDto, VarianceReason as ReasonDto, VarianceStatus as StatusDto } from "@smartrep/api-client";
import {
  blockerLabels, checkReceipt, parseEvaluation, reasonLabels, receiptMessage, statementInfo, varianceStatusInfo, type ReceiptLine,
} from "./variance-api";

const line = (productId: string, sent: number, counted: number, reason: ReceiptLine["reason"] = null): ReceiptLine =>
  ({ productId, code: productId, name: productId, sent, counted, reason });

/**
 * F5.11 لما غيّره F5.5: نطاق الاستلام بضاعة التحويل وحدها، والفرق لكل صنف على المرسل في السند نفسه، بلا مقاصة. كل نقص
 * يلزمه سبب، والزيادة تُبلَّغ كاملة، وإعادة العدّ لا تنزل عما دخل.
 */
describe("فحص الاستلام قبل إرساله", () => {
  it("المطابق لا يطلب سبباً", () => {
    const c = checkReceipt([line("a", 10, 10), line("b", 5, 5)]);
    expect(c).toMatchObject({ matched: true, valid: true, missingReason: [] });
  });

  it("النقص بلا سبب يمنع الإرسال، وبسببه يُقبل", () => {
    expect(checkReceipt([line("a", 10, 8)])).toMatchObject({ matched: false, valid: false, missingReason: ["a"] });
    expect(checkReceipt([line("a", 10, 8, "Damaged")])).toMatchObject({ matched: false, valid: true });
  });

  it("الزيادة في صنف لا تُقاصّ النقص في آخر: كلاهما فرق، والنقص يبقى بلا سبب", () => {
    const c = checkReceipt([line("a", 10, 12), line("b", 10, 8)]);
    expect(c.overage.map((l) => l.productId)).toEqual(["a"]);
    expect(c.shortage.map((l) => l.productId)).toEqual(["b"]);
    expect(c.valid).toBe(false);
  });

  it("الزيادة وحدها لا تطلب سبباً (تُسجَّل «زيادة في الصرف»)", () => {
    expect(checkReceipt([line("a", 10, 12)])).toMatchObject({ matched: false, valid: true });
  });

  it("إعادة العدّ لا تنزل عما دخل سابقاً", () => {
    expect(checkReceipt([line("a", 10, 6, "Lost")], { a: 7 })).toMatchObject({ valid: false, belowEntered: ["a"] });
    expect(checkReceipt([line("a", 10, 7, "Lost")], { a: 7 }).valid).toBe(true);
  });
});

describe("التسميات تغطي العقد", () => {
  it("كل حالة وإفادة وسبب في العقد لها اسم عربي", () => {
    for (const s of Object.values(StatusDto)) expect(varianceStatusInfo[s as keyof typeof varianceStatusInfo]?.label).toBeTruthy();
    for (const s of Object.values(StatementDto)) expect(statementInfo[s as keyof typeof statementInfo]?.label).toBeTruthy();
    for (const r of Object.values(ReasonDto)) expect(reasonLabels[r as string]).toBeTruthy();
  });

  it("«لم يرد» ليست موافقة، والتسوية الآلية تقول إنها ضمن التسامح", () => {
    expect(statementInfo.NoResponse.label).toContain("ليس موافقة");
    expect(receiptMessage({ status: "PendingVariance", varianceStatus: "AutoSettled" })[0]).toBe("استُلم وسُوّي الفرق آلياً");
    expect(receiptMessage({ status: "PendingVariance", varianceStatus: "AwaitingStatement" })[1]).toContain("معتمد مستقل");
    expect(receiptMessage({ status: "Received", varianceStatus: null })[0]).toBe("استُلم مطابقاً ✓");
  });
});

describe("تقييم التسامح كما حفظه الخادم", () => {
  it("يقرأ الموانع والأصناف، والقيم غائبة عمّن لا يرى التكلفة", () => {
    const json = JSON.stringify({
      Policy: {}, Disputed: false, DailyUsedBefore: null, Blockers: ["Overage", "ReasonNotEligible"],
      Lines: [{ ProductName: "ماء", Percent: 20, WithinPercent: false, WithinValue: true }],
    });
    const e = parseEvaluation(json)!;
    expect(e.eligible).toBe(false);
    expect(e.blockers.map((b) => blockerLabels[b])).toEqual(["في المستند زيادة (لا تسوية آلية للزيادة)", "نقص بسبب غير «تالف» أو «مفقود»"]);
    expect(e.lines[0]).toMatchObject({ productName: "ماء", withinPercent: false, value: undefined });
    expect(e.documentValue).toBeUndefined();
  });

  it("المؤهل: لا مانع وقد فُحص السقف اليومي", () => {
    expect(parseEvaluation(JSON.stringify({ Blockers: [], DailyUsedBefore: 0, Lines: [] }))!.eligible).toBe(true);
    expect(parseEvaluation("not json")).toBeNull();
  });
});
