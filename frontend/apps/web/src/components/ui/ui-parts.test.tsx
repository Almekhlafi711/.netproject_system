import { describe, expect, it, vi } from "vitest";
import { act, fireEvent, render, screen } from "@testing-library/react";
import { DetailList, SummaryList } from "./detail";
import { Segmented } from "./segmented";
import { StatusBadge, type StatusInfo } from "./fields";
import { FilterChips } from "./filter-chips";
import { askReason, confirmAction, DialogHost } from "./confirm";

describe("DetailList", () => {
  it("لا يعرض العناصر الفارغة أو المشروطة: ما يلزم فقط", () => {
    render(<DetailList items={[
      { label: "العميل", value: "بقالة النور" },
      { label: "الهاتف", value: null },
      { label: "الملاحظات", value: "" },
      false,
      { label: "المرجع", value: "INV-1", mono: true },
    ]} />);
    expect(screen.getByText("العميل")).toBeTruthy();
    expect(screen.queryByText("الهاتف")).toBeNull();
    expect(screen.queryByText("الملاحظات")).toBeNull();
    expect(screen.getByText("INV-1").getAttribute("dir")).toBe("ltr");
  });

  it("لا شيء يُعرض إن كانت كل القيم فارغة", () => {
    const { container } = render(<DetailList items={[{ label: "أ", value: undefined }]} />);
    expect(container.innerHTML).toBe("");
  });
});

describe("SummaryList", () => {
  it("سطر الإجمالي مميز بخط فاصل", () => {
    render(<SummaryList rows={[{ label: "قبل الخصم", value: "1,000" }, { label: "الصافي", value: "900", total: true }]} />);
    expect(screen.getByText("الصافي").parentElement!.className).toContain("border-t");
    expect(screen.getByText("قبل الخصم").parentElement!.className).not.toContain("border-t");
  });
});

describe("Segmented", () => {
  const options = [{ value: "", label: "الكل" }, { value: "Open", label: "مفتوحة", count: 4 }, { value: "Paid", label: "مسددة" }] as const;

  it("النقر يختار، والخيار المختار معلَن لقارئ الشاشة", () => {
    const change = vi.fn();
    render(<Segmented options={options} value="" onChange={change} aria-label="السداد" />);
    expect(screen.getByRole("radio", { name: "الكل" }).getAttribute("aria-checked")).toBe("true");
    fireEvent.click(screen.getByRole("radio", { name: /مفتوحة/ }));
    expect(change).toHaveBeenCalledWith("Open");
  });

  it("الأسهم تتنقل بين الخيارات (الأيسر هو التالي في العربية)", () => {
    const change = vi.fn();
    render(<Segmented options={options} value="Open" onChange={change} />);
    fireEvent.keyDown(screen.getByRole("radiogroup"), { key: "ArrowLeft" });
    expect(change).toHaveBeenLastCalledWith("Paid");
    fireEvent.keyDown(screen.getByRole("radiogroup"), { key: "ArrowRight" });
    expect(change).toHaveBeenLastCalledWith("");
  });
});

describe("StatusBadge", () => {
  it("يعرض الحالة من خريطة الوحدة، والقيمة غير المعروفة كما هي", () => {
    const map: Record<string, StatusInfo> = { Posted: { label: "مرحّلة", tone: "green" }, Draft: { label: "مسودة", tone: "slate" } };
    const { rerender } = render(<StatusBadge map={map} value="Posted" />);
    expect(screen.getByText("مرحّلة").className).toContain("text-success");
    rerender(<StatusBadge map={map} value="Unknown" />);
    expect(screen.getByText("Unknown")).toBeTruthy();
  });
});

describe("FilterChips", () => {
  it("«الكل» أولاً بالإجمالي، والخيارات الصفرية لا تُعرض", () => {
    const change = vi.fn();
    render(<FilterChips allLabel="كل الفئات" total={9} value="" onChange={change}
      options={[{ value: "ألبان", label: "ألبان", count: 6 }, { value: "منظفات", label: "منظفات", count: 0 }]} />);
    expect(screen.getByRole("button", { name: /كل الفئات/ }).getAttribute("aria-pressed")).toBe("true");
    expect(screen.queryByRole("button", { name: /منظفات/ })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /ألبان/ }));
    expect(change).toHaveBeenCalledWith("ألبان");
  });
});

describe("confirmAction / askReason", () => {
  it("التأكيد يعيد true، والتراجع false", async () => {
    render(<DialogHost />);
    let answer!: Promise<boolean>;
    act(() => { answer = confirmAction({ title: "إيقاف الفرع", confirmLabel: "إيقاف", danger: true }); });
    fireEvent.click(await screen.findByRole("button", { name: "إيقاف" }));
    await expect(answer).resolves.toBe(true);

    act(() => { answer = confirmAction({ title: "إيقاف الفرع", confirmLabel: "إيقاف" }); });
    fireEvent.click(await screen.findByRole("button", { name: "تراجع" }));
    await expect(answer).resolves.toBe(false);
  });

  it("السبب إلزامي ويُعاد مقصوصاً", async () => {
    render(<DialogHost />);
    let answer!: Promise<string | null>;
    act(() => { answer = askReason({ title: "رفض الجرد", confirmLabel: "رفض" }); });
    const submit = await screen.findByRole("button", { name: "رفض" });
    expect((submit as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "  الكميات لا تطابق  " } });
    fireEvent.click(submit);
    await expect(answer).resolves.toBe("الكميات لا تطابق");
  });
});
