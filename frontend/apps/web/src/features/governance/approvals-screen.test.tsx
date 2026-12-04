import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ApprovalsScreen } from "./approvals-screen";
import { approvalsApi, type ApprovalCard, type ApprovalPage, type ApprovalStats } from "./approvals-api";

vi.mock("../../workspace/workspace", () => ({ useWorkspace: () => ({ open: vi.fn() }) }));

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

const due = new Date(Date.now() + 86_400_000).toISOString();
const card = (id: string, type: string): ApprovalCard => ({
  id, type, sourceId: `s-${id}`, title: `طلب ${id}`, reference: null, reason: "تجاوز الحد", amount: 1000, documentValue: 1000, requestedByName: "مندوب",
  requestedAtUtc: due, requiredLevel: 1, currentLevel: 1, currentLevelName: "المشرف الميداني", status: "Pending", dueAtUtc: due, overdue: false,
  escalationCount: 0, decidedAtUtc: null, decidedByName: null, decisionNote: null, execution: "None", executionError: null, executedAtUtc: null,
  canDecide: false, isMine: false, steps: [],
});
const stats: ApprovalStats = { awaitingMe: 1, pendingInScope: 161, overdue: 0, escalatedOpen: 0, decidedToday: 0, averageDecisionHours: 0, byType: [] };
const byType = [{ type: "Expense", count: 160 }, { type: "SalesInvoice", count: 1 }];
const page = (n: number, type: string | null): ApprovalPage => ({
  items: [card(`${type ?? "all"}-${n}`, type ?? "Expense")], page: n, pageSize: 50, totalCount: type === "SalesInvoice" ? 1 : 161, totalPages: 0, byType,
});

afterEach(() => vi.restoreAllMocks());

/**
 * F2.12 (قرار بوابة سبرنت 2): كانت الشاشة تعدّ الأنواع وتصفّي من أول 150 طلباً حمّلتها. الآن الأعداد من الخادم على الصندوق
 * كله، والتصفية بالنوع وتقليب الصفحات طلبات إلى الخادم، وكل تصفية تعود إلى الصفحة الأولى.
 */
describe("مركز الاعتمادات: صفحات من الخادم", () => {
  it("الأعداد من الخادم على الصندوق كله، والتقليب والتصفية بالنوع طلبات إليه", async () => {
    vi.spyOn(approvalsApi, "stats").mockResolvedValue(stats);
    const list = vi.spyOn(approvalsApi, "list").mockImplementation((_box, type, n) => Promise.resolve(page(n, type)));

    wrap(<ApprovalsScreen />);

    expect(await screen.findByRole("button", { name: "الكل (161)" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "مصروف (160)" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "فاتورة (1)" })).toBeTruthy();
    expect(screen.getByText("161 طلب")).toBeTruthy();
    expect(screen.getByText("1 / 4")).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "الصفحة التالية" }));
    expect((await screen.findAllByText("طلب all-2")).length).toBeGreaterThan(0);
    expect(screen.getByText("2 / 4")).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "فاتورة (1)" }));
    expect((await screen.findAllByText("طلب SalesInvoice-1")).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: "الصفحة التالية" })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: "كل المعلّق" }));
    await waitFor(() => expect(list).toHaveBeenLastCalledWith("Pending", "SalesInvoice", 1));
    expect(list.mock.calls.map((c) => c.join("|"))).toEqual(["Mine||1", "Mine||2", "Mine|SalesInvoice|1", "Pending|SalesInvoice|1"]);
  });
});
