import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { DataTable, type Column } from "./data-table";

interface Row { id: string; name: string; amount: number; note: string }

const rows: Row[] = [
  { id: "1", name: "بقالة النور", amount: 1200, note: "أول" },
  { id: "2", name: "مركز الأمل", amount: 300, note: "ثاني" },
];

const columns: Column<Row>[] = [
  { key: "name", header: "العميل", value: (r) => r.name, render: (r) => r.name },
  { key: "amount", header: "المبلغ", value: (r) => r.amount, render: (r) => String(r.amount) },
  { key: "note", header: "ملاحظة", value: (r) => r.note, hidden: true, render: (r) => r.note },
  { key: "act", header: "", isAction: true, render: (r) => <button type="button">إجراء {r.id}</button> },
];

const table = (props: Partial<Parameters<typeof DataTable<Row>>[0]> = {}) => (
  <DataTable columns={columns} rows={rows} rowKey={(r) => r.id} total={rows.length} page={1} pageSize={20} onPageChange={() => {}} exportName="test-table" {...props} />
);

/** الجدول (عرض الحاسوب): البطاقات الخاصة بالهاتف تُعرض معه في jsdom بلا CSS، فنحصر البحث في <table>. */
const desktop = () => within(screen.getByRole("table"));

describe("DataTable", () => {
  it("يعرض الأعمدة الظاهرة فقط، والمخفية تبقى في قائمة «الأعمدة»", () => {
    render(table());
    expect(desktop().getByText("العميل")).toBeTruthy();
    expect(desktop().queryByText("ملاحظة")).toBeNull();
    expect(desktop().queryByText("أول")).toBeNull();
  });

  it("نقرة واحدة على الصف تفتح السجل", () => {
    const open = vi.fn();
    render(table({ onRowOpen: open }));
    fireEvent.click(desktop().getByText("مركز الأمل"));
    expect(open).toHaveBeenCalledWith(rows[1]);
  });

  it("زر داخل الصف يخصه هو ولا يفتح السجل", () => {
    const open = vi.fn();
    render(table({ onRowOpen: open }));
    fireEvent.click(desktop().getByText("إجراء 1"));
    expect(open).not.toHaveBeenCalled();
  });

  it("Enter على الصف المركَّز يفتحه (لوحة المفاتيح)", () => {
    const open = vi.fn();
    render(table({ onRowOpen: open }));
    const row = desktop().getByText("بقالة النور").closest("tr")!;
    fireEvent.keyDown(row, { key: "Enter" });
    expect(open).toHaveBeenCalledWith(rows[0]);
  });

  it("الصفوف لا تُعلَن أزراراً حين لا يوجد ما يُفتح", () => {
    render(table());
    expect(desktop().getByText("بقالة النور").closest("tr")!.getAttribute("role")).toBeNull();
  });

  it("اختيار الأعمدة يُحفظ لكل جدول ويُستعاد عند العودة", () => {
    const { unmount } = render(table());
    fireEvent.click(screen.getByRole("button", { name: /الأعمدة/ }));
    fireEvent.click(screen.getByRole("checkbox", { name: "ملاحظة" }));
    expect(desktop().getByText("أول")).toBeTruthy();
    unmount();

    render(table());
    expect(desktop().getByText("أول")).toBeTruthy();
    expect(JSON.parse(localStorage.getItem("sr.table.test-table.hidden")!)).toEqual([]);
  });

  it("الترتيب بالنقر على رأس العمود تصاعدياً ثم تنازلياً", () => {
    render(table());
    const names = () => desktop().getAllByRole("row").slice(1).map((r) => r.textContent);
    fireEvent.click(desktop().getByRole("button", { name: /المبلغ/ }));
    expect(names()[0]).toContain("مركز الأمل");
    fireEvent.click(desktop().getByRole("button", { name: /المبلغ/ }));
    expect(names()[0]).toContain("بقالة النور");
  });

  it("رسالة الفراغ والخطأ", () => {
    const { rerender } = render(table({ rows: [], emptyText: "لا عملاء." }));
    expect(desktop().getByText("لا عملاء.")).toBeTruthy();
    rerender(table({ error: "انقطع الاتصال" }));
    expect(desktop().getByRole("alert").textContent).toBe("انقطع الاتصال");
  });

  it("فلاتر الشاشة تُعرض في شريط الجدول ويُستغنى عن البحث السريع", () => {
    render(table({ filters: <span>فلتر الحالة</span>, quickSearch: false }));
    expect(screen.getByText("فلتر الحالة")).toBeTruthy();
    expect(screen.queryByLabelText("بحث في الصفحة")).toBeNull();
  });
});
