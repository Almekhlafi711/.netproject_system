import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ReceiveModal } from "./receive-modal";
import { varianceApi } from "./variance-api";
import type { Transfer } from "./inventory-api";

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

const transfer = (over: Partial<Transfer> = {}): Transfer => ({
  id: "t1", number: "TR-1", kind: "Loading", status: "InTransit", fromLocationId: "w", fromName: "المستودع", toLocationId: "v", toName: "سيارة",
  dispatchedByName: "أمين", dispatchedAtUtc: new Date().toISOString(), receivedByName: null, receivedAtUtc: null, receiveNote: null, settledByName: null,
  variance: 0, notes: null, canReceive: true, round: 0, varianceId: null,
  lines: [
    { productId: "water", productCode: "W", productName: "ماء", quantity: 10, received: null, systemQuantity: null, difference: null },
    { productId: "juice", productCode: "J", productName: "عصير", quantity: 5, received: null, systemQuantity: null, difference: null },
  ],
  ...over,
});

const submit = () => screen.getByRole("button", { name: "تأكيد الاستلام" }) as HTMLButtonElement;

afterEach(() => vi.restoreAllMocks());

/** F5.11: نافذة الاستلام بنطاق التحويل وحده، بسبب لكل صنف ناقص، وبالزيادة كاملة. */
describe("نافذة الاستلام", () => {
  it("النقص يطلب سبباً لكل صنف، ويُرسل السبب مع العدد", async () => {
    const receive = vi.spyOn(varianceApi, "receive").mockResolvedValue({ status: "PendingVariance", varianceId: "v1", varianceStatus: "AwaitingStatement" });
    wrap(<ReceiveModal transfer={transfer()} onClose={() => {}} />);

    fireEvent.change(screen.getByLabelText("المعدود من ماء"), { target: { value: "7" } });
    expect(screen.getByText("نقص 3")).toBeTruthy();
    expect(submit().disabled).toBe(true);

    fireEvent.change(screen.getByLabelText("سبب نقص ماء"), { target: { value: "Damaged" } });
    expect(screen.getByText("وصل تالفاً؛ يبقى عندك معزولاً لا يُباع")).toBeTruthy();
    expect(submit().disabled).toBe(false);

    fireEvent.click(submit());
    await waitFor(() => expect(receive).toHaveBeenCalled());
    const lines = receive.mock.calls[0]![1];
    expect(lines.map((l) => [l.productId, l.counted, l.reason])).toEqual([["water", 7, "Damaged"], ["juice", 5, null]]);
  });

  it("الزيادة تُبلَّغ كاملة بلا سبب، ويُقال إنها لا تُباع قبل الاعتماد", () => {
    wrap(<ReceiveModal transfer={transfer()} onClose={() => {}} />);
    fireEvent.change(screen.getByLabelText("المعدود من عصير"), { target: { value: "8" } });
    expect(screen.getByText("زيادة 3")).toBeTruthy();
    expect(screen.queryByLabelText("سبب نقص عصير")).toBeNull();
    expect(screen.getByText(/لا تدخل رصيدك المتاح للبيع/)).toBeTruthy();
    expect(submit().disabled).toBe(false);
  });

  it("إعادة العدّ تبدأ من العدّ السابق، ولا تنزل عما دخل", () => {
    const recount = transfer({
      status: "Recount", round: 1,
      lines: [{ productId: "water", productCode: "W", productName: "ماء", quantity: 10, received: 7, systemQuantity: null, difference: null }],
    });
    wrap(<ReceiveModal transfer={recount} onClose={() => {}} />);
    expect(screen.getByText(/أُعيد التحويل للعدّ/)).toBeTruthy();
    expect((screen.getByLabelText("المعدود من ماء") as HTMLInputElement).value).toBe("7");

    fireEvent.change(screen.getByLabelText("المعدود من ماء"), { target: { value: "6" } });
    fireEvent.change(screen.getByLabelText("سبب نقص ماء"), { target: { value: "Lost" } });
    expect(screen.getByText("لا ينزل عن 7 دخلت سابقاً")).toBeTruthy();
    expect(submit().disabled).toBe(true);
  });
});
