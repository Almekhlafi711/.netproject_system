/**
 * طباعة عنصر واحد من الشاشة (الفاتورة أو السند أو كشف الحساب) دون بقية التطبيق:
 * نعلّمه بصنف printing-target فتُخفي قواعد @media print كل ما عداه، ثم نزيل العلامة بعد الطباعة.
 */
export function printElement(element: HTMLElement | null) {
  if (!element) return;
  element.classList.add("printing-target");
  const cleanup = () => {
    element.classList.remove("printing-target");
    window.removeEventListener("afterprint", cleanup);
  };
  window.addEventListener("afterprint", cleanup);
  window.print();
}
