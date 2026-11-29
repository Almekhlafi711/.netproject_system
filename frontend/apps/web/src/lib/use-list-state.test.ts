import { describe, expect, it } from "vitest";
import { act, renderHook } from "@testing-library/react";
import { useListState } from "./use-list-state";

const initial = { status: "", unassigned: false };

describe("useListState", () => {
  it("أي فلتر يعيد إلى الصفحة الأولى", () => {
    const { result } = renderHook(() => useListState(initial));
    act(() => result.current.setPage(4));
    act(() => result.current.set("status", "Open"));
    expect(result.current.page).toBe(1);
    expect(result.current.filters.status).toBe("Open");
  });

  it("البحث يُرسل بـ Enter مقصوصاً، ومسح الحقل يعيد الكل فوراً", () => {
    const { result } = renderHook(() => useListState(initial));
    act(() => result.current.setSearch("  نور "));
    expect(result.current.query).toBe("");
    act(() => result.current.submit());
    expect(result.current.query).toBe("نور");
    act(() => result.current.setPage(3));
    act(() => result.current.setSearch(""));
    expect(result.current.query).toBe("");
    expect(result.current.page).toBe(1);
  });

  it("عدّ الفلاتر الفعّالة وإعادتها", () => {
    const { result } = renderHook(() => useListState(initial));
    act(() => {
      result.current.set("status", "Open");
      result.current.set("unassigned", true);
    });
    expect(result.current.activeCount(["status", "unassigned"])).toBe(2);
    act(() => result.current.reset(["unassigned"]));
    expect(result.current.filters).toEqual({ status: "Open", unassigned: false });
    act(() => result.current.reset());
    expect(result.current.filters).toEqual(initial);
  });
});
