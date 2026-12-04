import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { Drawer, Modal } from "./overlay";

describe("نافذة داخل لوحة جانبية", () => {
  it("إغلاق النافذة لا يغلق اللوحة التي فُتحت منها", () => {
    const closeDrawer = vi.fn();
    const { rerender } = render(
      <Drawer open onClose={closeDrawer} title="الموظف">
        <Modal open onClose={() => {}} title="منح صلاحية">محتوى</Modal>
      </Drawer>,
    );
    rerender(
      <Drawer open onClose={closeDrawer} title="الموظف">
        <Modal open={false} onClose={() => {}} title="منح صلاحية">محتوى</Modal>
      </Drawer>,
    );
    expect(closeDrawer).not.toHaveBeenCalled();

    fireEvent.click(screen.getAllByRole("button", { name: "إغلاق" })[0]!);
    expect(closeDrawer).toHaveBeenCalledOnce();
  });

  it("وإغلاق اللوحة نفسها (Esc) يصلها", () => {
    const closeDrawer = vi.fn();
    const { container } = render(<Drawer open onClose={closeDrawer} title="الموظف">محتوى</Drawer>);
    container.querySelector("dialog")!.close();
    expect(closeDrawer).toHaveBeenCalledOnce();
  });
});
