import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ReactNode } from "react";
import { act, renderHook, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ApiError } from "@smartrep/shared";
import { useAction } from "./use-action";

const toast = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn() }));
vi.mock("../components/ui/toast", () => ({ toast }));

function wrapper(client: QueryClient) {
  return ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}

describe("useAction", () => {
  beforeEach(() => {
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it("النجاح: رسالة من النتيجة، ثم إعادة قراءة ما تغيّر، ثم إجراء الشاشة", async () => {
    const client = new QueryClient();
    const invalidate = vi.spyOn(client, "invalidateQueries");
    const done = vi.fn();
    const { result } = renderHook(() => useAction({
      run: (amount: number) => Promise.resolve({ number: "RCP-1", amount }),
      success: (r) => [`رُحّل السند ${r.number}`, `بمبلغ ${r.amount}`],
      failure: "تعذر الترحيل",
      invalidate: [["sales"], ["field"]],
      onSuccess: done,
    }), { wrapper: wrapper(client) });

    await act(() => result.current.mutateAsync(500));
    expect(toast.success).toHaveBeenCalledWith("رُحّل السند RCP-1", "بمبلغ 500");
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ["sales"] });
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ["field"] });
    expect(done).toHaveBeenCalledWith({ number: "RCP-1", amount: 500 }, 500);
  });

  it("الفشل: العنوان من الشاشة والتفصيل سبب الرفض من الخادم (NFR-14)", async () => {
    const client = new QueryClient();
    const { result } = renderHook(() => useAction({
      run: () => Promise.reject(new ApiError({ status: 422, title: "قاعدة عمل", detail: "تجاوز الحد الائتماني" })),
      failure: "تعذر الترحيل",
    }), { wrapper: wrapper(client) });

    act(() => result.current.mutate());
    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(toast.error.mock.calls[0]![0]).toBe("تعذر الترحيل");
    expect(toast.error.mock.calls[0]![1]).toContain("تجاوز الحد الائتماني");
    expect(toast.success).not.toHaveBeenCalled();
  });
});
