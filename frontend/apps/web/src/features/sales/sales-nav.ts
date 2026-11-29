import { useWorkspace } from "../../workspace/workspace";
import { createScreenRequest } from "../../workspace/screen-request";

/** فتح فاتورة في تبويب خاص بها (شاشة متعددة النسخ). */
export function useOpenInvoice() {
  const { open } = useWorkspace();
  return (invoice: { id: string; number?: string | null; customerName?: string }) =>
    open({ key: `sales.invoice:${invoice.id}`, screen: "sales.invoice", title: invoice.number ?? `مسودة · ${invoice.customerName ?? ""}`, params: { id: invoice.id } });
}

export function useOpenReceipt() {
  const { open } = useWorkspace();
  return (receipt: { id: string; number: string }) => open({ key: `sales.receipt:${receipt.id}`, screen: "sales.receipt", title: receipt.number, params: { id: receipt.id } });
}

/** كشف حساب عميل. */
export function useOpenStatement() {
  const { open } = useWorkspace();
  return (customer: { id: string; name: string }) =>
    open({ key: `sales.statement:${customer.id}`, screen: "sales.statement", title: `كشف ${customer.name}`, params: { id: customer.id } });
}

/** «حصّل من هذا العميل» من أي شاشة: تفتح شاشة التحصيل ونافذة السند معبّأة بالعميل (وفاتورة محددة إن وُجدت). */
export const collectRequest = createScreenRequest<{ customerId: string; customerName: string; invoiceId?: string }>("sales-collect");

export function useCollect() {
  const { open } = useWorkspace();
  return (target: { customerId: string; customerName: string; invoiceId?: string }) => {
    open({ key: "sales.collections", screen: "sales.collections", title: "التحصيل" });
    collectRequest.request(target);
  };
}

/** فتح نقطة البيع (للعميل الذي في زيارته الآن). */
export function useOpenPos() {
  const { open } = useWorkspace();
  return () => open({ key: "sales.pos", screen: "sales.pos", title: "نقطة البيع" });
}
