import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeftRight, Check, UserRound } from "lucide-react";
import { FormModal } from "../../components/ui/form-modal";
import { Field, TextArea, TextInput } from "../../components/ui/fields";
import { initials } from "../messages/messages-api";
import { money } from "../catalog/catalog-api";
import { customersApi, debtLabels, type Debt } from "./customers-api";

/**
 * نافذة الإسناد والتحويل (FR-07، BR-04): اختيار المندوب من بطاقات تُظهر حجم محفظة كل مندوب،
 * وتاريخ السريان، وقرار مسؤولية الدين القائم. تعمل لعميل واحد أو لمجموعة (نقل محفظة).
 */
export function TransferModal({
  open, onClose, customerIds, currentRepId, title, onDone,
}: { open: boolean; onClose: () => void; customerIds: string[]; currentRepId?: string | null; title: string; onDone?: () => void }) {
  const [repId, setRepId] = useState("");
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10));
  const [debt, setDebt] = useState<Debt>("PreviousRep");
  const [reason, setReason] = useState("");

  useEffect(() => {
    if (open) {
      setRepId("");
      setReason("");
      setDebt("PreviousRep");
      setDate(new Date().toISOString().slice(0, 10));
    }
  }, [open]);

  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: open });

  const assign = useAction({
    run: () => customersApi.assign({ customerIds, repId, effectiveFrom: date, debtResponsibility: debt, reason: reason || null }),
    success: (count) => [count > 1 ? `حُوّل ${count} عميلاً` : "تم الإسناد", "الإسناد السابق أُغلق بتاريخه ولم يُحذف."],
    failure: "تعذر الإسناد",
    invalidate: [["crm"]],
    onSuccess: () => {
      onDone?.();
      onClose();
    },
  });

  const isTransfer = !!currentRepId || customerIds.length > 1;

  return (
    <FormModal open={open} onClose={onClose} size="lg" title={title}
      submitLabel={<>{isTransfer ? "تنفيذ التحويل" : "إسناد"}</>} submitIcon={<ArrowLeftRight className="size-4" />} submitting={assign.isPending} canSubmit={!!repId} onSubmit={() => assign.mutate()}>
      <div className="space-y-5">
        <div>
          <p className="mb-2 text-sm font-medium">المندوب الجديد</p>
          <div className="grid grid-cols-1 max-h-64 gap-2 overflow-auto sm:grid-cols-2">
            {reps.data?.map((r) => {
              const selected = r.repId === repId;
              const current = r.repId === currentRepId;
              return (
                <button key={r.repId} type="button" disabled={current} onClick={() => setRepId(r.repId)}
                  className={`relative flex items-center gap-3 rounded-xl p-3 text-start ring-1 transition ${selected ? "bg-primary-soft ring-2 ring-primary" : "ring-line hover:bg-surface-alt"} disabled:cursor-not-allowed disabled:opacity-50`}>
                  <span className={`grid size-10 place-items-center rounded-full text-sm font-bold ${selected ? "bg-primary text-primary-fg" : "bg-surface-alt text-primary"}`}>{initials(r.name)}</span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-semibold">{r.name}{current && <span className="ms-1 text-xs text-muted">(الحالي)</span>}</span>
                    <span className="block text-xs text-muted">{r.customers} عميل · حدود {money(r.totalCreditLimit)}</span>
                  </span>
                  {selected && <Check className="animate-pop size-5 text-primary" />}
                </button>
              );
            })}
            {reps.data?.length === 0 && <p className="col-span-2 flex items-center gap-2 text-sm text-muted"><UserRound className="size-4" /> لا مناديب نشطون ضمن نطاقك.</p>}
          </div>
        </div>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="تاريخ السريان" hint="لا يكون في المستقبل، ولا قبل بداية الإسناد الحالي">
            <TextInput type="date" dir="ltr" value={date} max={new Date().toISOString().slice(0, 10)} onChange={(e) => setDate(e.target.value)} />
          </Field>
          <Field label="السبب"><TextInput value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: إعادة توزيع المنطقة" /></Field>
        </div>

        {isTransfer && (
          <div>
            <p className="mb-2 text-sm font-medium">مسؤولية الدين القائم</p>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
              {(Object.keys(debtLabels) as Debt[]).map((d) => (
                <button key={d} type="button" onClick={() => setDebt(d)}
                  className={`rounded-xl p-3 text-start text-sm ring-1 transition ${debt === d ? "bg-primary-soft font-semibold text-primary ring-2 ring-primary" : "ring-line hover:bg-surface-alt"}`}>
                  {debtLabels[d]}
                </button>
              ))}
            </div>
            <p className="mt-2 text-xs text-muted">الفواتير السابقة تبقى منسوبة لمن أصدرها في كل الأحوال.</p>
          </div>
        )}
        {customerIds.length > 1 && <TextArea readOnly value={`سيُحوَّل ${customerIds.length} عميلاً دفعة واحدة. إن رُفض أحدهم لا يُحوَّل أي منهم.`} className="text-xs text-muted" rows={1} />}
      </div>
    </FormModal>
  );
}
