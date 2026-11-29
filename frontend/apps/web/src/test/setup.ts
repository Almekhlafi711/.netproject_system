import { afterEach } from "vitest";
import { cleanup } from "@testing-library/react";

afterEach(() => {
  cleanup();
  localStorage.clear();
});

// jsdom لا ينفّذ نوافذ <dialog> الأصلية: نحاكي الفتح والإغلاق بما تحتاجه Modal فقط
HTMLDialogElement.prototype.showModal = function showModal(this: HTMLDialogElement) {
  this.setAttribute("open", "");
};
HTMLDialogElement.prototype.close = function close(this: HTMLDialogElement) {
  this.removeAttribute("open");
  this.dispatchEvent(new Event("close"));
};

// CSS.escape غير متاح في jsdom
if (!globalThis.CSS?.escape) {
  (globalThis as { CSS?: Partial<typeof CSS> }).CSS = { ...globalThis.CSS, escape: (s: string) => s.replace(/["\\]/g, "\\$&") };
}
