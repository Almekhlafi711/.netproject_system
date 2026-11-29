import { describe, expect, it } from "vitest";
import { fmtMoney, fmtNumber, fromIso, toIso, toLatinDigits } from "./format";

describe("format", () => {
  it("الأرقام لاتينية دائماً مع فواصل الآلاف (NFR-14)", () => {
    expect(fmtNumber(1234567.891)).toBe("1,234,567.89");
    expect(fmtMoney(1234567.5)).toBe("1,234,568");
    expect(fmtNumber(null)).toBe("—");
  });

  it("الأرقام الهندية المكتوبة تتحول إلى لاتينية", () => {
    expect(toLatinDigits("١٢٣٫٥")).toBe("123.5");
    expect(toLatinDigits("۴۵۶")).toBe("456");
  });

  it("التاريخ المحلي yyyy-mm-dd لا UTC (بعد منتصف الليل يبقى اليوم الصحيح)", () => {
    expect(toIso(new Date(2026, 10, 27, 0, 30))).toBe("2026-11-27");
    expect(toIso(fromIso("2026-02-05"))).toBe("2026-02-05");
  });
});
