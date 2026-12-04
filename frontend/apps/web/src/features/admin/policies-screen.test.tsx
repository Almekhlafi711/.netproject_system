import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Permissions } from "@smartrep/shared";
import policyKeys from "../../../../../../backend/src/BuildingBlocks/SmartRep.SharedKernel/Policies/PolicyKeys.cs?raw";
import { PoliciesScreen, policiesApi, policiesScope, policyCategoryNames } from "./policies-screen";

vi.mock("../../lib/auth", () => ({ useAuth: () => ({ user: { id: "gm", permissions: ["governance.policies.business"] } }) }));

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

afterEach(() => vi.restoreAllMocks());

/**
 * F2.11 (من F2.7): السياسات بفئاتها وصاحب كل فئة. الخادم يعيد لكلٍّ فئاته، والشاشة تسميها كلها بالعربية (لا مفتاح خام)،
 * وتقول للمستخدم أي جانب يضبط.
 */
describe("السياسات على العقد النهائي", () => {
  it("لكل فئة في الخادم اسم عربي في الشاشة", () => {
    const categories = [...policyKeys.matchAll(/public const string \w+ = "([a-z]+)";/g)].flatMap((m) => (m[1] ? [m[1]] : []));

    expect(categories).toEqual(expect.arrayContaining(["approval", "field", "planning", "sales", "security", "tracking", "forecast"]));
    expect(categories.filter((c) => !policyCategoryNames[c])).toEqual([]);
  });

  it("تقول لكلٍّ أي جانب يضبط", () => {
    expect(policiesScope((p) => p === Permissions.governance.policiesBusiness)).toMatch(/^السياسات التجارية/);
    expect(policiesScope((p) => p === Permissions.governance.policiesTechnical)).toMatch(/^السياسات التقنية/);
  });

  it("تعرض فئات المدير العام بأسمائها", async () => {
    vi.spyOn(policiesApi, "list").mockResolvedValue([
      { key: "approval.level1.max_amount", value: "500000", valueType: "FractionalNumber", category: "approval", description: "حد المشرف", minValue: 0, maxValue: 1e9 },
      { key: "field.closing.cash_tolerance", value: "1000", valueType: "FractionalNumber", category: "field", description: "تسامح الإغلاق", minValue: 0, maxValue: 1e7 },
    ]);

    wrap(<PoliciesScreen />);

    expect(await screen.findByRole("heading", { name: "الاعتماد" })).toBeTruthy();
    expect(screen.getByRole("heading", { name: "الميدان: المصروفات والإغلاق اليومي" })).toBeTruthy();
    expect(screen.getByText(/السياسات التجارية/)).toBeTruthy();
  });
});
