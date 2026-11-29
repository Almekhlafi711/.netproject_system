import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { FormModal } from "./form-modal";
import { TextArea, TextInput } from "./fields";

function setup(props: Partial<Parameters<typeof FormModal>[0]> = {}) {
  const onSubmit = vi.fn();
  const onClose = vi.fn();
  render(
    <FormModal open onClose={onClose} title="مصروف" submitLabel="تسجيل" onSubmit={onSubmit} {...props}>
      <TextInput aria-label="المبلغ" />
      <TextArea aria-label="البيان" />
      <button>زر داخلي</button>
    </FormModal>,
  );
  return { onSubmit, onClose };
}

describe("FormModal", () => {
  it("Enter في حقل يؤكد", () => {
    const { onSubmit } = setup();
    fireEvent.keyDown(screen.getByLabelText("المبلغ"), { key: "Enter" });
    expect(onSubmit).toHaveBeenCalledTimes(1);
  });

  it("لا يؤكد وهو غير مكتمل أو أثناء الحفظ (لا إرسال مكرر)", () => {
    const { onSubmit } = setup({ canSubmit: false });
    fireEvent.keyDown(screen.getByLabelText("المبلغ"), { key: "Enter" });
    expect(onSubmit).not.toHaveBeenCalled();
    expect((screen.getByRole("button", { name: "تسجيل" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("Enter داخل نص متعدد الأسطر سطر جديد، و Ctrl+Enter يؤكد", () => {
    const { onSubmit } = setup();
    fireEvent.keyDown(screen.getByLabelText("البيان"), { key: "Enter" });
    expect(onSubmit).not.toHaveBeenCalled();
    fireEvent.keyDown(screen.getByLabelText("البيان"), { key: "Enter", ctrlKey: true });
    expect(onSubmit).toHaveBeenCalledTimes(1);
  });

  it("مستندات الأسطر: Enter بعد كمية لا يرحّل المستند، و Ctrl+Enter يؤكد", () => {
    const { onSubmit } = setup({ submitOnEnter: false });
    fireEvent.keyDown(screen.getByLabelText("المبلغ"), { key: "Enter" });
    expect(onSubmit).not.toHaveBeenCalled();
    fireEvent.keyDown(screen.getByLabelText("المبلغ"), { key: "Enter", ctrlKey: true });
    expect(onSubmit).toHaveBeenCalledTimes(1);
  });

  it("زر التأكيد يؤكد، وأي زر آخر داخل النموذج لا يرسله", () => {
    const { onSubmit } = setup();
    fireEvent.click(screen.getByRole("button", { name: "زر داخلي" }));
    expect(onSubmit).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "تسجيل" }));
    expect(onSubmit).toHaveBeenCalledTimes(1);
  });

  it("«إلغاء» يغلق دون تأكيد", () => {
    const { onSubmit, onClose } = setup();
    fireEvent.click(screen.getByRole("button", { name: "إلغاء" }));
    expect(onClose).toHaveBeenCalled();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("الإجراء الخطر بزر أحمر والملخص بجانب الأزرار", () => {
    setup({ danger: true, summary: <span>الإجمالي 1,500</span> });
    expect(screen.getByRole("button", { name: "تسجيل" }).className).toContain("bg-danger");
    expect(screen.getByText("الإجمالي 1,500")).toBeTruthy();
  });
});
