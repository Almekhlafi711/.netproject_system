import { describe, expect, it } from "vitest";
import { costGroups, profitChain, type Statement } from "./profit-api";

/** قائمة دخل بأصفار، تُملأ منها الحقول التي يحتاجها كل اختبار. التكاليف سالبة كما يعيدها الخادم. */
const statement = (s: Partial<Statement>): Statement => ({
  grossSales: 0, discounts: 0, returns: 0, netSales: 0, cogs: 0, grossProfit: 0,
  fuel: 0, depreciation: 0, timeCost: 0, fieldEstimate: 0, creditCost: 0, contribution: 0,
  fixedCost: 0, structural: 0, commission: 0, netProfit: 0,
  tradeDiscount: 0, incentive: 0, transport: 0, promotion: 0,
  supervision: 0, management: 0, regionSupport: 0,
  grossMargin: 0, netMargin: 0, costToServe: 0,
  ...s,
});

// مجمل 1000 − ميدان 100 − قناة 20 − ائتمان 10 − هيكل (ثابت 100 + هيكلية 70 + عمولة 25) = 675
const sample = statement({
  grossProfit: 1000,
  fuel: -50, depreciation: -20, timeCost: -30,
  incentive: -5, transport: -15,
  creditCost: -10,
  fixedCost: -100, supervision: -40, management: -20, regionSupport: -10, structural: -70, commission: -25,
  netProfit: 675,
});

describe("سلسلة الربح", () => {
  it("مجمل الربح + مجموعات التكاليف = صافي الربح", () => {
    const chain = profitChain(sample);
    expect(chain[0]).toMatchObject({ label: "مجمل الربح", value: 1000, total: true });
    expect(chain.at(-1)).toMatchObject({ label: "صافي الربح", value: 675, total: true });
    const steps = chain.slice(1, -1).reduce((sum, s) => sum + s.value, 0);
    expect(chain[0]!.value + steps).toBe(chain.at(-1)!.value);
  });

  it("الحصة الهيكلية تُعرض بتفصيلها ولا تُحسب مرتين مع إجماليها", () => {
    const structure = costGroups(sample).find((g) => g.key === "structure")!;
    expect(structure.value).toBe(-195);
    expect(structure.parts.map((p) => p.name)).toEqual([
      "الحصة الثابتة (راتب وبدلات ومركبة)", "حصة المشرف المباشر", "حصة مدير المبيعات", "الدعم التشغيلي للمنطقة", "العمولة",
    ]);
  });

  it("يحذف البنود الصفرية والمجموعات الفارغة", () => {
    const direct = statement({ grossProfit: 500, fuel: -40, commission: -10, netProfit: 450 });
    const groups = costGroups(direct);
    expect(groups.map((g) => g.key)).toEqual(["field", "structure"]);
    expect(groups[0]!.parts).toEqual([{ name: "الوقود", value: -40 }]);
  });

  it("يعتمد على الإجمالي الهيكلي حين لا يرسل الخادم تفصيله", () => {
    const legacy = { ...statement({ grossProfit: 300, structural: -60, netProfit: 240 }), supervision: undefined, management: undefined, regionSupport: undefined } as unknown as Statement;
    const structure = costGroups(legacy).find((g) => g.key === "structure")!;
    expect(structure.value).toBe(-60);
    const chain = profitChain(legacy);
    expect(chain[0]!.value + chain.slice(1, -1).reduce((s, x) => s + x.value, 0)).toBe(240);
  });
});
