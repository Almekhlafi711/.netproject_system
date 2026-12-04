import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import * as client from "@smartrep/api-client";
import { setSession } from "../../lib/api";
import { BranchesScreen } from "./branches-screen";
import { orgApi, type Branch, type Company } from "./org-api";

vi.mock("../../lib/auth", () => ({ useAuth: () => ({ user: { id: "m", permissions: ["org.structure.read", "org.structure.manage"] } }) }));

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

const hourAgo = new Date(Date.now() - 3_600_000).toISOString();
const company: Company = { id: "c", code: "ACME", name: "شركة التجربة", taxNumber: "300100", isActive: true, sourceSystem: "erp-main", syncedAtUtc: hourAgo };
const branch = (over: Partial<Branch>): Branch => ({
  id: "b1", code: "B01", name: "فرع صنعاء", city: "صنعاء", address: null, phone: null, costCenterCode: "CC-100", isActive: true,
  sourceSystem: "erp-main", syncedAtUtc: hourAgo, createdAtUtc: hourAgo, ...over,
});

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
  setSession(null);
});

/**
 * F2.11: الشركة والفروع قراءة فقط من نظام الشركة (ADR-0007)، والهيكل على العميل المولَّد من العقد: لا نقطة لإدارتهما في العقد
 * ولا دالة في الواجهة، والشاشة تعرض المصدر وآخر مزامنة ومركز التكلفة بلا أي زر تعديل، ولو لمن يدير المناطق والفرق.
 */
describe("الشركة والفروع على العقد النهائي", () => {
  it("لا نقطة لإنشاء الفروع أو تعديلها أو إيقافها ولا لتعديل الشركة، في العقد ولا في الواجهة", () => {
    const writes = (names: string[]) => names.filter((n) => /^(post|put|delete|patch)Org(Branches|Company)/.test(n));

    expect(writes(Object.keys(client))).toEqual([]);
    expect(Object.keys(orgApi).filter((k) => /branch|company/i.test(k))).toEqual(["company", "branches", "allBranches"]);
  });

  it("تعرض الشركة والفروع بمصدرها وآخر مزامنة ومركز التكلفة، بلا جديد ولا تعديل ولا إيقاف", async () => {
    vi.spyOn(orgApi, "company").mockResolvedValue(company);
    vi.spyOn(orgApi, "branches").mockResolvedValue({
      items: [branch({}), branch({ id: "b2", code: "B02", name: "فرع عدن", costCenterCode: null, sourceSystem: null, syncedAtUtc: null, isActive: false })],
      page: 1, pageSize: 20, totalCount: 2, totalPages: 1, hasNextPage: false, hasPreviousPage: false,
    });

    wrap(<BranchesScreen />);

    expect(await screen.findByText("شركة التجربة")).toBeTruthy();
    expect((await screen.findAllByText("فرع صنعاء")).length).toBeGreaterThan(0);
    expect(screen.getAllByText("CC-100").length).toBeGreaterThan(0);
    expect(screen.getAllByText("erp-main").length).toBeGreaterThanOrEqual(2);
    expect(screen.getAllByText("يدوي").length).toBeGreaterThan(0);
    expect(screen.getByText(/لا تُعدَّل هنا/)).toBeTruthy();
    for (const label of [/جديد/, /تعديل/, /إيقاف/]) expect(screen.queryByRole("button", { name: label })).toBeNull();
  });

  it("المناطق والفرق تُرسل إلى نقاطها في العقد", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(new Response(JSON.stringify("t1"), { status: 201, headers: { "Content-Type": "application/json" } })));
    vi.stubGlobal("fetch", fetchMock);

    await orgApi.createTeam({ branchId: "b1", territoryId: null, code: "T9", name: "فريق" });
    await orgApi.deactivateTerritory("x1");

    const calls = fetchMock.mock.calls.map(([url, init]) => `${(init as RequestInit).method} ${url as string}`);
    expect(calls).toEqual(["POST /api/v1/org/teams", "POST /api/v1/org/territories/x1/deactivate"]);
  });
});
