import { useEffect, useMemo, useState } from "react";
import { PackageCheck } from "lucide-react";
import { useAction } from "../../lib/use-action";
import { FormModal } from "../../components/ui/form-modal";
import { Field, SelectInput, TextArea } from "../../components/ui/fields";
import { qty, type Transfer } from "./inventory-api";
import { checkReceipt, receiptMessage, shortageReasons, varianceApi, type ReceiptLine, type ShortageReason } from "./variance-api";

const reasonOptions = (Object.keys(shortageReasons) as ShortageReason[]).map((k) => ({ value: k, label: shortageReasons[k].label }));
const toNumber = (v: string) => Number(v.replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d))).replace(/[^\d.]/g, "")) || 0;

/**
 * استلام تحويل (F5.11 لما غيّره F5.5). النطاق بضاعة هذا التحويل وحدها: يعدّ المستلم ما وصله من كل صنف في السند،
 * والفرق يُحسب على المرسل في السند نفسه لا على رصيده السابق. كل صنف ناقص يلزمه سبب (ادعاء يُسمع فيه المرسل)،
 * والزيادة تُبلَّغ كاملة فتُسجَّل فرقاً معلّقاً لا يُباع حتى يُعتمد. وفي إعادة العدّ لا ينزل العدّ عما دخل سابقاً.
 */
export function ReceiveModal({ transfer, onClose }: { transfer: Transfer | null; onClose: () => void }) {
  const [lines, setLines] = useState<ReceiptLine[]>([]);
  const [note, setNote] = useState("");
  const recount = transfer?.status === "Recount";
  // ما دخل الوجهة من هذا السند في الجولة السابقة: الأقل من المبلَّغ والمرسل
  const entered = useMemo(
    () => (recount ? Object.fromEntries((transfer?.lines ?? []).map((l) => [l.productId, Math.min(l.received ?? 0, l.quantity)])) : {}),
    [transfer, recount],
  );

  useEffect(() => {
    if (!transfer) return;
    setLines(transfer.lines.map((l) => ({ productId: l.productId, code: l.productCode, name: l.productName, sent: l.quantity, counted: recount ? (l.received ?? l.quantity) : l.quantity, reason: null })));
    setNote("");
  }, [transfer, recount]);

  const check = checkReceipt(lines, entered);
  const set = (id: string, patch: Partial<ReceiptLine>) => setLines((ls) => ls.map((l) => (l.productId === id ? { ...l, ...patch } : l)));

  const save = useAction({
    run: () => varianceApi.receive(transfer!.id, lines, note),
    success: (r) => receiptMessage(r),
    failure: "تعذر الاستلام",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={!!transfer} onClose={onClose} size="lg" title={`${recount ? "إعادة عدّ" : "استلام"} ${transfer?.number ?? ""}`}
      submitLabel="تأكيد الاستلام" submitIcon={<PackageCheck className="size-4" />} submitting={save.isPending} canSubmit={check.valid && lines.length > 0}
      onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <p className="text-sm text-muted">
          اعدد ما وصلك من هذا التحويل فقط، دون ما كان عندك قبله. إن نقص صنف فاختر سببه، وإن زاد فأدخل العدد كاملاً.
        </p>
        {recount && (
          <p className="rounded-lg bg-warning-soft px-3 py-2 text-sm text-warning">
            أُعيد التحويل للعدّ بعد قرار المعتمد. ما دخل رصيدك سابقاً يبقى، والعدّ الجديد لا ينزل عنه.
          </p>
        )}
        <div className="overflow-hidden rounded-xl ring-1 ring-line">
          <table className="w-full text-sm">
            <thead className="bg-surface-alt text-xs text-muted">
              <tr>
                <th className="px-3 py-2 text-start font-medium">الصنف</th>
                <th className="px-3 py-2 text-start font-medium">المرسل</th>
                <th className="px-3 py-2 text-start font-medium">المعدود</th>
                <th className="px-3 py-2 text-start font-medium">الفرق</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {lines.map((l) => {
                const diff = l.counted - l.sent;
                const below = check.belowEntered.includes(l.productId);
                return (
                  <tr key={l.productId} className={diff < 0 ? "bg-danger-soft/40" : diff > 0 ? "bg-warning-soft/40" : ""}>
                    <td className="px-3 py-2 align-top">
                      <p className="font-medium">{l.name}</p>
                      <p dir="ltr" className="whitespace-nowrap text-end font-mono text-[11px] text-faint">{l.code}</p>
                    </td>
                    <td className="px-3 py-2 align-top font-mono tabular-nums">{qty(l.sent)}</td>
                    <td className="px-3 py-2 align-top">
                      <input dir="ltr" lang="en" inputMode="decimal" value={l.counted} onFocus={(e) => e.target.select()}
                        onChange={(e) => set(l.productId, { counted: toNumber(e.target.value) })}
                        className={`w-20 rounded-lg border bg-transparent py-1 text-center font-mono tabular-nums outline-none ${below ? "border-danger" : "border-line"}`}
                        aria-label={`المعدود من ${l.name}`} />
                      {below && <p className="mt-1 text-[11px] text-danger">لا ينزل عن {qty(entered[l.productId])} دخلت سابقاً</p>}
                    </td>
                    <td className="px-3 py-2 align-top">
                      {diff === 0 && <span className="text-xs text-success">مطابق</span>}
                      {diff > 0 && <span className="text-xs font-semibold text-warning">زيادة {qty(diff)}</span>}
                      {diff < 0 && (
                        <div className="space-y-1">
                          <span className="text-xs font-semibold text-danger">نقص {qty(-diff)}</span>
                          <SelectInput aria-label={`سبب نقص ${l.name}`} value={l.reason ?? ""} placeholder="السبب…" options={reasonOptions}
                            onChange={(e) => set(l.productId, { reason: (e.target.value || null) as ShortageReason | null })} />
                          {l.reason && <p className="text-[11px] text-muted">{shortageReasons[l.reason].hint}</p>}
                        </div>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {check.overage.length > 0 && (
          <p className="rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning">
            الزيادة تُسجَّل فرقاً على هذا السند ولا تدخل رصيدك المتاح للبيع حتى يُتحقق من مصدرها وتكلفتها وتُعتمد تسويتها.
          </p>
        )}
        {!check.matched && (
          <p className="rounded-lg bg-info-soft px-3 py-2 text-xs text-info">
            يدخل رصيدك الآن ما وصل مطابقاً للسند. الفرق واقعة مسجلة: يُطلب فيها رد المرسل، ثم يعتمدها معتمد مستقل ليس طرفاً فيها.
          </p>
        )}
        {!check.matched && <Field label="ملاحظة (اختيارية)"><TextArea value={note} onChange={(e) => setNote(e.target.value)} placeholder="تفاصيل تساعد المرسل والمعتمد" /></Field>}
      </div>
    </FormModal>
  );
}
