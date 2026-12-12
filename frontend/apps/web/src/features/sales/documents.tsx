import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Check, FileMinus2, FileText, Printer, ReceiptText, RotateCcw, ShieldAlert, TrendingUp, Undo2, X } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { canSeeProfit, useAuth } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { printElement } from "../../lib/print";
import { fmtDate, fmtDateTime, toIso } from "../../lib/format";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { Badge, Field, TextArea, TextInput } from "../../components/ui/fields";
import { Skeleton } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { useCollect, useOpenInvoice, useOpenReceipt } from "./sales-nav";
import {
  decisionText, invoiceStatusInfo, methodInfo, money, newDocumentId, newIdempotencyKey, paymentInfo, pct, qty, reasonsOf, returnStatusInfo, salesApi, type InvoiceDetail,
  type ItemCondition,
} from "./sales-api";

// ============================================================================
// عناصر الورقة المطبوعة المشتركة
// ============================================================================

function Paper({ children, paperRef }: { children: ReactNode; paperRef: React.RefObject<HTMLDivElement | null> }) {
  return (
    <div ref={paperRef} className="relative mx-auto w-full max-w-[860px] overflow-hidden rounded-xl bg-surface p-8 shadow-card ring-1 ring-line print:rounded-none print:p-0">
      {children}
    </div>
  );
}

function Letterhead({ branch, title, number, children }: { branch: string; title: string; number: string | null; children?: ReactNode }) {
  return (
    <header className="flex items-start justify-between gap-6 border-b-2 border-primary pb-5">
      <div className="flex items-center gap-3">
        <span className="grid size-12 place-items-center rounded-xl bg-primary text-xl font-black text-white">S</span>
        <div>
          <p className="text-lg font-black text-primary">SmartRep للتوزيع</p>
          <p className="text-xs text-muted">{branch}</p>
        </div>
      </div>
      <div className="text-end">
        <p className="text-xl font-black">{title}</p>
        <p dir="ltr" className="mt-0.5 font-mono text-sm font-bold text-primary">{number ?? "— بلا رقم —"}</p>
        {children}
      </div>
    </header>
  );
}

function Stamp({ text, tone, className = "end-10 top-28" }: { text: string; tone: "green" | "red" | "amber" | "slate" | "blue"; className?: string }) {
  const color = { green: "var(--sr-success)", red: "var(--sr-danger)", amber: "var(--sr-warning)", slate: "var(--sr-faint)", blue: "var(--sr-info)" }[tone];
  return (
    <span className={`pointer-events-none absolute -rotate-12 rounded-lg border-[3px] px-4 py-1.5 text-lg font-black tracking-wide opacity-80 ${className}`}
      style={{ borderColor: color, color }}>
      {text}
    </span>
  );
}

function Meta({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-6 gap-y-3 py-5 text-sm sm:grid-cols-3">
      {items.map(([k, v]) => (
        <div key={k}>
          <dt className="text-[11px] text-faint">{k}</dt>
          <dd className="font-semibold">{v}</dd>
        </div>
      ))}
    </dl>
  );
}

function Signatures({ left, right }: { left: string; right: string }) {
  return (
    <div className="mt-10 grid grid-cols-2 gap-10 text-center text-xs text-muted">
      {[right, left].map((s) => <div key={s}><div className="mb-1 h-10 border-b border-dashed border-line-strong" />{s}</div>)}
    </div>
  );
}

const paperFooter = <p className="mt-8 border-t border-line pt-3 text-center text-[10px] text-faint">مستند صادر آلياً من منصة SmartRep برقم رسمي متسلسل من الخادم (FR-09) — لا يُعدَّل بعد ترحيله، ويُصحَّح بمستند عكسي (BR-07).</p>;

const creditReasons = ["خطأ في سعر الفاتورة", "خصم متفق عليه لم يُطبَّق", "تسوية تجارية مع العميل", "تعويض عن تأخر التسليم"];

/**
 * إشعار دائن على فاتورة مرحّلة (UC-13، BR-07): الفاتورة لا تُعدَّل، والتصحيح المالي مستند رسمي بسببه. تُعرض نتيجته قبل الإصدار:
 * كم يُخصم من رصيد الفاتورة، وكم يبقى رصيداً دائناً للعميل.
 */
function CreditNoteModal({ inv, open: isOpen, onClose }: { inv: InvoiceDetail; open: boolean; onClose: () => void }) {
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState(creditReasons[0]!);
  const [detail, setDetail] = useState("");
  const value = Number(amount) || 0;
  const applied = Math.min(value, inv.balance);
  const extra = Math.max(0, value - applied);
  const fullReason = detail.trim() ? `${reason}: ${detail.trim()}` : reason;
  const valid = value > 0 && value <= inv.creditable && fullReason.length >= 5;
  const issue = useAction({
    run: () => salesApi.issueCreditNote(inv.id, { amount: value, reason: fullReason }),
    success: (r) => [`صدر الإشعار الدائن ${r.number}`, r.customerCredit > 0 ? `خُصم ${money(r.appliedToInvoice)} من الفاتورة، ورصيد دائن للعميل ${money(r.customerCredit)}` : `خُصم ${money(r.appliedToInvoice)} من رصيد الفاتورة`],
    failure: "تعذر إصدار الإشعار",
    invalidate: [["sales"]],
    onSuccess: () => {
      setAmount("");
      setDetail("");
      onClose();
    },
  });
  return (
    <FormModal open={isOpen} onClose={onClose} title={`إشعار دائن على ${inv.number}`} submitLabel="إصدار الإشعار"
      submitIcon={<FileMinus2 className="size-4" />} submitting={issue.isPending} canSubmit={valid} onSubmit={() => issue.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <p className="rounded-lg bg-info-soft p-3 text-sm text-info">
          الفاتورة المرحّلة لا تُعدَّل (BR-07): التصحيح المالي يصدر بإشعار دائن مرقّم بسببه، ويُخصم من صافي مبيعاتها في الربحية ويُصدَّر إلى ERP.
          لإعادة البضاعة نفسها استخدم «مرتجع».
        </p>
        <div className="grid grid-cols-3 gap-2 text-center text-xs">
          <span className="rounded-lg bg-surface-alt p-2">إجمالي الفاتورة<b className="block text-sm tabular-nums">{money(inv.total)}</b></span>
          <span className="rounded-lg bg-surface-alt p-2">المتبقي عليها<b className="block text-sm tabular-nums">{money(inv.balance)}</b></span>
          <span className="rounded-lg bg-surface-alt p-2">الحد الأقصى للإشعار<b className="block text-sm tabular-nums">{money(inv.creditable)}</b></span>
        </div>
        <Field label="المبلغ (شامل الضريبة)" required error={value > inv.creditable ? `يتجاوز الحد ${money(inv.creditable)}` : undefined}>
          <TextInput type="number" value={amount} onChange={(e) => setAmount(e.target.value)} placeholder="0" />
        </Field>
        <Field label="السبب" required>
          <div className="flex flex-wrap gap-2">
            {creditReasons.map((r) => (
              <button key={r} type="button" onClick={() => setReason(r)}
                className={`rounded-md px-3 py-1.5 text-sm ring-1 ${reason === r ? "bg-primary-soft font-semibold text-primary ring-primary/40" : "ring-line hover:bg-surface-alt"}`}>{r}</button>
            ))}
          </div>
        </Field>
        <Field label="تفصيل (يُحفظ في المستند)"><TextInput value={detail} onChange={(e) => setDetail(e.target.value)} placeholder="مثال: السعر الصحيح 1,150 بدل 1,250 للكرتون" /></Field>
        {value > 0 && (
          <div className="rounded-lg bg-surface-alt p-3 text-sm">
            <p>يُخصم من رصيد الفاتورة: <b className="tabular-nums">{money(applied)}</b> ← يبقى عليها <b className="tabular-nums">{money(inv.balance - applied)}</b></p>
            {extra > 0 && <p className="mt-1 text-info">والزائد <b className="tabular-nums">{money(extra)}</b> رصيد دائن للعميل (الفاتورة مسددة) يُخصم من ذمته.</p>}
          </div>
        )}
      </div>
    </FormModal>
  );
}

// ============================================================================
// الفاتورة
// ============================================================================

export function InvoiceDocumentScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const { user } = useAuth();
  const { open } = useWorkspace();
  const paper = useRef<HTMLDivElement>(null);
  const queryClient = useQueryClient();
  const collect = useCollect();
  const openReceipt = useOpenReceipt();
  const [returning, setReturning] = useState(false);
  const [rejecting, setRejecting] = useState(false);
  const [crediting, setCrediting] = useState(false);
  const invoice = useQuery({
    queryKey: ["sales", "invoice", id],
    queryFn: () => salesApi.invoice(id),
    refetchInterval: (q) => (q.state.data?.status === "PendingApproval" ? 8000 : false),
  });

  const approve = useAction({
    run: () => salesApi.approveInvoice(id),
    success: (r) => [decisionText(r, "اعتُمدت الفاتورة ورُحّلت"), r.final ? "خُصمت الكميات من سيارة المندوب." : undefined],
    failure: "تعذر الاعتماد",
    invalidate: [["sales"]],
  });
  const cancel = useAction({
    run: () => salesApi.cancelInvoice(id),
    success: "أُلغيت الفاتورة",
    failure: "تعذر الإلغاء",
    invalidate: [["sales"]],
  });

  if (invoice.isPending) return <Skeleton className="mx-auto h-[700px] max-w-[860px] !rounded-xl" />;
  if (!invoice.data) return null;
  const inv = invoice.data;
  const status = invoiceStatusInfo[inv.status];
  const stamp = inv.status !== "Posted"
    ? { text: status.label, tone: status.tone === "violet" ? "slate" as const : status.tone as "amber" }
    : inv.balance <= 0 ? { text: inv.returned > 0 && inv.paid === 0 ? "مرتجعة" : "مدفوعة", tone: "green" as const }
      : inv.paid > 0 ? { text: "مدفوعة جزئياً", tone: "blue" as const } : { text: inv.overdue ? "متأخرة السداد" : "آجلة", tone: inv.overdue ? "red" as const : "amber" as const };
  // الربحية لمن يملك catalog.cost.read وحده (F3.13)؛ الخادم لا يرسل التكلفة لغيره
  const showCost = can(user, Permissions.catalog.costRead);

  return (
    <section className="space-y-4">
      <div className="no-print mx-auto flex max-w-[860px] flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Badge tone={status.tone} dot>{status.label}</Badge>
          <Badge tone={paymentInfo[inv.paymentType].tone}>{paymentInfo[inv.paymentType].label}</Badge>
          {inv.isMigrated && <Badge tone="slate">منقولة من النظام السابق</Badge>}
        </div>
        <div className="flex flex-wrap gap-2">
          {inv.canCollect && <Button size="sm" icon={<ReceiptText className="size-3.5" />} onClick={() => collect({ customerId: inv.customerId, customerName: inv.customerName, invoiceId: inv.id })}>تحصيل</Button>}
          {inv.canReturn && <Button size="sm" icon={<Undo2 className="size-3.5" />} onClick={() => setReturning(true)}>مرتجع</Button>}
          {inv.canCancel && <Button size="sm" variant="danger" loading={cancel.isPending} onClick={() => cancel.mutate()}>إلغاء الطلب</Button>}
          {inv.canCreditNote && <Button size="sm" icon={<FileMinus2 className="size-3.5" />} onClick={() => setCrediting(true)}>إشعار دائن</Button>}
          {inv.status === "Posted" && canSeeProfit(user) && (
            <Button size="sm" icon={<TrendingUp className="size-3.5" />} onClick={() => open({ key: `profit.operation:${inv.id}`, screen: "profit.operation", title: `ربحية ${inv.number}`, params: { id: inv.id } })}>ربحيتها</Button>
          )}
          <Button size="sm" variant="primary" icon={<Printer className="size-3.5" />} onClick={() => printElement(paper.current)}>طباعة</Button>
        </div>
      </div>

      {inv.status === "PendingApproval" && <ApprovalPanel inv={inv} approving={approve.isPending} onApprove={() => approve.mutate()} onReject={() => setRejecting(true)} />}

      <div className="mx-auto grid grid-cols-1 max-w-[1180px] items-start gap-4 xl:grid-cols-[minmax(0,860px)_300px]">
        <Paper paperRef={paper}>
          <Stamp text={stamp.text} tone={stamp.tone} />
          <Letterhead branch={inv.branchName} title={inv.paymentType === "Cash" ? "فاتورة مبيعات نقدية" : "فاتورة مبيعات آجلة"} number={inv.number} />
          <Meta items={[
            ["تاريخ الفاتورة", fmtDate(inv.invoiceDate, { day: "numeric", month: "long", year: "numeric" })],
            ["تاريخ الاستحقاق", inv.paymentType === "Credit" ? fmtDate(inv.dueDate, { day: "numeric", month: "long", year: "numeric" }) : "فوري"],
            ["المندوب", inv.repName],
            ["قائمة الأسعار", inv.priceListName ?? "—"],
            ["وقت الترحيل", inv.postedAtUtc ? fmtDateTime(inv.postedAtUtc) : "—"],
            ["المصدر", inv.linkedToVisit ? "زيارة ميدانية موثقة" : inv.isMigrated ? "رصيد افتتاحي" : "—"],
          ]} />

          <div className="mb-5 rounded-xl bg-surface-alt p-4 text-sm">
            <p className="text-[11px] text-faint">العميل</p>
            <p className="text-base font-bold">{inv.customerName} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-muted">{inv.customerCode}</span></p>
            <p className="mt-1 text-xs text-muted">
              {[inv.customerAddress, inv.customerPhone && `هاتف ${inv.customerPhone}`, inv.customerTaxNumber && `الرقم الضريبي ${inv.customerTaxNumber}`].filter(Boolean).join(" · ") || "—"}
            </p>
          </div>

          <table className="w-full text-sm">
            <thead>
              <tr className="border-y border-line bg-surface-alt text-[11px] text-muted">
                <th className="py-2 ps-2 text-start font-medium">#</th>
                <th className="py-2 text-start font-medium">الصنف</th>
                <th className="py-2 text-center font-medium">الكمية</th>
                <th className="py-2 text-end font-medium">السعر</th>
                <th className="py-2 text-center font-medium">الخصم</th>
                <th className="py-2 text-end font-medium">الصافي</th>
                <th className="py-2 text-end font-medium">الضريبة</th>
                <th className="py-2 pe-2 text-end font-medium">الإجمالي</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {inv.lines.map((l, i) => (
                <tr key={l.productId} className="align-top">
                  <td className="py-2.5 ps-2 text-faint tabular-nums">{i + 1}</td>
                  <td className="py-2.5">
                    <p className="font-semibold">{l.name}</p>
                    <p className="text-[11px] text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{l.code}</span>{l.autoRuleName && ` · ${l.autoRuleName}`}</p>
                    {l.returnedQuantity > 0 && <p className="text-[11px] font-semibold text-danger">مرتجع {qty(l.returnedQuantity)}</p>}
                  </td>
                  <td className="py-2.5 text-center tabular-nums">{qty(l.quantity)} <span className="text-[10px] text-faint">{l.unit}</span></td>
                  <td className="py-2.5 text-end tabular-nums">{money(l.listPrice)}</td>
                  <td className="py-2.5 text-center tabular-nums">{l.discountPercent ? pct(l.discountPercent) : "—"}</td>
                  <td className="py-2.5 text-end tabular-nums">{money(l.netAmount)}</td>
                  <td className="py-2.5 text-end tabular-nums text-muted">{l.taxAmount ? money(l.taxAmount) : "—"}</td>
                  <td className="py-2.5 pe-2 text-end font-semibold tabular-nums">{money(l.lineTotal)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          <div className="mt-5 flex flex-wrap items-start justify-between gap-6">
            <div className="max-w-xs text-xs text-muted">
              {inv.notes && <p><b>ملاحظة:</b> {inv.notes}</p>}
              {inv.decidedByName && <p className="mt-1">اعتمدها {inv.decidedByName} {inv.decisionNote && `— «${inv.decisionNote}»`}</p>}
            </div>
            <dl className="w-72 space-y-1.5 text-sm">
              <TotalRow label="الإجمالي قبل الخصم" value={money(inv.gross)} />
              <TotalRow label="الخصومات" value={inv.discount ? `\u200E− ${money(inv.discount)}` : "0"} />
              <TotalRow label="الضريبة" value={money(inv.tax)} />
              <div className="flex justify-between rounded-lg bg-primary px-3 py-2 text-white"><dt className="font-bold">الإجمالي</dt><dd className="text-lg font-black tabular-nums">{money(inv.total)} ر.ي</dd></div>
              {inv.status === "Posted" && (
                <>
                  <TotalRow label="المحصَّل" value={money(inv.paid)} />
                  {inv.returned > 0 && <TotalRow label="المرتجع" value={money(inv.returned)} />}
                  {inv.credited > 0 && <TotalRow label="إشعارات دائنة" value={money(inv.credited)} />}
                  <div className={`flex justify-between border-t border-line pt-1.5 font-bold ${inv.balance > 0 ? (inv.overdue ? "text-danger" : "text-fg") : "text-success"}`}>
                    <dt>المتبقي</dt><dd className="tabular-nums">{money(inv.balance)}</dd>
                  </div>
                </>
              )}
            </dl>
          </div>

          <Signatures right="توقيع المندوب" left="توقيع واستلام العميل" />
          {paperFooter}
        </Paper>

        <aside className="no-print space-y-4">
          <Card>
            <h3 className="mb-3 font-bold">سجل التسديد</h3>
            {inv.payments.length === 0 && <p className="text-sm text-faint">لا تسديدات بعد</p>}
            <ol className="space-y-2">
              {inv.payments.map((p) => (
                <li key={p.receiptId}>
                  <button onClick={() => openReceipt({ id: p.receiptId, number: p.number })} className="flex w-full items-center gap-3 rounded-lg p-2 text-start hover:bg-surface-alt">
                    <span className="grid size-8 place-items-center rounded-full bg-success-soft text-success"><Check className="size-4" /></span>
                    <span className="min-w-0 flex-1">
                      <span dir="ltr" className="block font-mono text-xs font-semibold">{p.number}</span>
                      <span className="text-[11px] text-muted">{fmtDate(p.date)} · {p.isAutomatic ? "سداد فوري" : methodInfo[p.method].label}</span>
                    </span>
                    <b className="text-sm tabular-nums">{money(p.amount)}</b>
                  </button>
                </li>
              ))}
            </ol>
            {inv.status === "Posted" && (
              <div className="mt-3">
                <div className="mb-1 flex justify-between text-[11px] text-muted"><span>نسبة السداد</span><span className="tabular-nums">{pct(inv.total ? ((inv.paid + inv.returned) / inv.total) * 100 : 0)}</span></div>
                <div className="h-2 overflow-hidden rounded-full bg-surface-alt"><div className="h-full rounded-full bg-success" style={{ width: `${inv.total ? ((inv.paid + inv.returned) / inv.total) * 100 : 0}%` }} /></div>
              </div>
            )}
          </Card>
          {inv.creditNotes.length > 0 && (
            <Card>
              <h3 className="mb-3 font-bold">الإشعارات الدائنة</h3>
              <ul className="space-y-2.5 text-sm">
                {inv.creditNotes.map((c) => (
                  <li key={c.id} className="space-y-0.5">
                    <p className="flex items-center justify-between gap-2">
                      <span><span dir="ltr" className="whitespace-nowrap font-mono text-xs">{c.number}</span> <Badge tone={c.fromReturn ? "slate" : "red"}>{c.fromReturn ? "من مرتجع" : "تصحيح"}</Badge></span>
                      <b className="tabular-nums">{money(c.amount)}</b>
                    </p>
                    <p className="text-[11px] text-muted">{fmtDate(c.date)}{c.issuedByName && ` · ${c.issuedByName}`} · {c.reason}</p>
                    {c.amount > c.appliedToInvoice && <p className="text-[11px] text-info">رصيد دائن للعميل {money(c.amount - c.appliedToInvoice)}</p>}
                  </li>
                ))}
              </ul>
            </Card>
          )}
          {inv.returns.length > 0 && (
            <Card>
              <h3 className="mb-3 font-bold">المرتجعات</h3>
              <ul className="space-y-2 text-sm">
                {inv.returns.map((r) => (
                  <li key={r.id} className="flex items-center justify-between gap-2">
                    <span><span dir="ltr" className="whitespace-nowrap font-mono text-xs">{r.number ?? "معلّق"}</span> <Badge tone={returnStatusInfo[r.status].tone}>{returnStatusInfo[r.status].label}</Badge></span>
                    <b className="tabular-nums">{money(r.total)}</b>
                  </li>
                ))}
              </ul>
            </Card>
          )}
          {showCost && inv.cost !== undefined && (
            <Card>
              <h3 className="mb-3 font-bold">الربحية الإجمالية</h3>
              <dl className="space-y-1.5 text-sm">
                <TotalRow label="الصافي قبل الضريبة" value={money(inv.net)} />
                <TotalRow label="تكلفة البضاعة (BR-15)" value={money(inv.cost)} />
                <div className="flex justify-between border-t border-line pt-1.5 font-bold"><dt>الهامش</dt><dd className={`tabular-nums ${inv.net - inv.cost < 0 ? "text-danger" : "text-success"}`}>{money(inv.net - inv.cost)} · {pct(inv.net ? ((inv.net - inv.cost) / inv.net) * 100 : 0)}</dd></div>
              </dl>
              <p className="mt-2 text-[11px] text-faint">صافي الربح بعد تكاليف الخدمة (النقل والوقت والعمولة) يظهر في وحدة الربحية.</p>
            </Card>
          )}
        </aside>
      </div>

      <ReturnModal invoice={returning ? inv : null} onClose={() => setReturning(false)} />
      <ReasonModal open={rejecting} title="رفض الفاتورة" onClose={() => setRejecting(false)}
        onSubmit={(reason) => salesApi.rejectInvoice(id, reason).then(() => { toast.success("رُفضت الفاتورة"); void queryClient.invalidateQueries({ queryKey: ["sales"] }); })} />
      <CreditNoteModal inv={inv} open={crediting} onClose={() => setCrediting(false)} />
    </section>
  );
}

function TotalRow({ label, value }: { label: string; value: string }) {
  return <div className="flex justify-between"><dt className="text-muted">{label}</dt><dd className="tabular-nums">{value}</dd></div>;
}

/** لوحة قرار الاعتماد: تعرض للمعتمِد سبب الإيقاف بالأرقام (الحد والذمة، أو الخصم والصلاحية). */
function ApprovalPanel({ inv, approving, onApprove, onReject }: { inv: InvoiceDetail; approving: boolean; onApprove: () => void; onReject: () => void }) {
  const reasons = reasonsOf(inv.approvalReasons);
  const maxManual = Math.max(0, ...inv.lines.map((l) => l.manualDiscountPercent));
  return (
    <div className="no-print mx-auto max-w-[860px] rounded-xl bg-warning-soft p-4 ring-1 ring-warning/30">
      <div className="flex flex-wrap items-start gap-4">
        <ShieldAlert className="size-6 shrink-0 text-warning" />
        <div className="min-w-0 flex-1 space-y-1 text-sm">
          <p className="font-bold text-warning">فاتورة موقوفة بانتظار الاعتماد (BR-06)</p>
          {reasons.credit && <p>الذمة {money(inv.openBalanceAtSale)} + الفاتورة {money(inv.total)} = <b>{money(inv.openBalanceAtSale + inv.total)}</b> تتجاوز الحد {money(inv.creditLimitAtSale)} بـ <b className="text-danger">{money(inv.openBalanceAtSale + inv.total - inv.creditLimitAtSale)}</b> ر.ي</p>}
          {reasons.discount && <p>أعلى خصم يدوي <b>{pct(maxManual)}</b> وصلاحية المندوب <b>{pct(inv.repMaxDiscountAtSale)}</b></p>}
          <p className="text-xs text-muted">طلبها {inv.repName} · {fmtDateTime(inv.createdAtUtc)}</p>
        </div>
        {inv.canApprove ? (
          <div className="flex gap-2">
            <Button variant="primary" icon={<Check className="size-4" />} loading={approving} onClick={onApprove}>اعتماد وترحيل</Button>
            <Button variant="danger" icon={<X className="size-4" />} onClick={onReject}>رفض</Button>
          </div>
        ) : <Badge tone="amber">بانتظار المشرف</Badge>}
      </div>
    </div>
  );
}

/** نافذة سبب (للرفض) موحدة. */
export function ReasonModal({ open, title, onClose, onSubmit }: { open: boolean; title: string; onClose: () => void; onSubmit: (reason: string) => Promise<unknown> }) {
  const [reason, setReason] = useState("");
  const save = useAction({
    run: () => onSubmit(reason.trim()),
    failure: "تعذر التنفيذ",
    onSuccess: () => {
      setReason("");
      onClose();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title={title} submitLabel="تأكيد"
      submitting={save.isPending} canSubmit={!!reason.trim()} onSubmit={() => save.mutate()} danger>
      <Field label="السبب" required><TextArea value={reason} onChange={(e) => setReason(e.target.value)} placeholder="يظهر للمندوب ويُحفظ في سجل المستند" /></Field>
    </FormModal>
  );
}

/** طلب مرتجع من الفاتورة: الكمية لا تتجاوز المتبقي من كل سطر، ولكل سطر حالة (سليم يعود للسيارة / تالف يُعزل). */
function ReturnModal({ invoice, onClose }: { invoice: InvoiceDetail | null; onClose: () => void }) {
  const [lines, setLines] = useState<Record<string, { quantity: number; condition: ItemCondition }>>({});
  const [reason, setReason] = useState("");
  // هوية طلب المرتجع ثابتة حتى ينجح أو تُفتح فاتورة أخرى (F7.1)
  const [documentId, setDocumentId] = useState(newDocumentId);
  useEffect(() => setDocumentId(newDocumentId()), [invoice?.id]);
  const key = useMemo(() => newIdempotencyKey(), [documentId, invoice?.id, JSON.stringify(lines), reason]); // eslint-disable-line react-hooks/exhaustive-deps
  const presets = ["تلف في العبوات", "قرب انتهاء الصلاحية", "خطأ في الطلب", "بضاعة لم تُبع (اتفاق)"];
  const selected = Object.entries(lines).filter(([, l]) => l.quantity > 0);
  const total = invoice ? selected.reduce((s, [id, l]) => s + l.quantity * (invoice.lines.find((x) => x.productId === id)?.unitGross ?? 0), 0) : 0;

  const save = useAction({
    run: () => salesApi.createReturn({ documentId, invoiceId: invoice!.id, reason, lines: selected.map(([productId, l]) => ({ productId, ...l })) }, key),
    success: () => ["أُرسل المرتجع للاعتماد", "عند اعتماده يعود السليم لسيارتك ويُعدَّل رصيد العميل."],
    failure: "تعذر تسجيل المرتجع",
    invalidate: [["sales"]],
    onSuccess: () => {
      setLines({});
      setReason("");
      setDocumentId(newDocumentId());
      onClose();
    },
  });

  return (
    <FormModal open={!!invoice} onClose={onClose} size="lg" title={`مرتجع على ${invoice?.number ?? ""}`}
      submitLabel={<>إرسال للاعتماد · {money(total)}</>} submitIcon={<RotateCcw className="size-4" />} submitting={save.isPending} canSubmit={!!selected.length && !!reason.trim()} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="overflow-hidden rounded-xl ring-1 ring-line">
          <table className="w-full text-sm">
            <thead className="bg-surface-alt text-xs text-muted">
              <tr><th className="px-3 py-2 text-start font-medium">الصنف</th><th className="px-3 py-2 font-medium">المتبقي</th><th className="px-3 py-2 font-medium">المرتجع</th><th className="px-3 py-2 font-medium">الحالة</th></tr>
            </thead>
            <tbody className="divide-y divide-line">
              {invoice?.lines.map((l) => {
                const remaining = l.quantity - l.returnedQuantity;
                const cur = lines[l.productId] ?? { quantity: 0, condition: "Sound" as ItemCondition };
                return (
                  <tr key={l.productId} className={remaining <= 0 ? "opacity-40" : ""}>
                    <td className="px-3 py-2"><p className="font-medium">{l.name}</p><p className="text-[11px] text-faint">{money(l.unitGross)} للوحدة</p></td>
                    <td className="px-3 py-2 text-center tabular-nums">{qty(remaining)}</td>
                    <td className="px-3 py-2">
                      <TextInput type="number" min={0} max={remaining} disabled={remaining <= 0} value={cur.quantity}
                        onChange={(e) => setLines((s) => ({ ...s, [l.productId]: { ...cur, quantity: Math.min(remaining, Math.max(0, Number(e.target.value) || 0)) } }))}
                        className="!w-20 text-center" aria-label={`كمية مرتجع ${l.name}`} />
                    </td>
                    <td className="px-3 py-2">
                      <div className="inline-flex rounded-lg bg-surface-alt p-0.5 text-xs">
                        {(["Sound", "Damaged"] as ItemCondition[]).map((c) => (
                          <button key={c} disabled={remaining <= 0} onClick={() => setLines((s) => ({ ...s, [l.productId]: { ...cur, condition: c } }))}
                            className={`rounded-md px-2.5 py-1 font-semibold ${cur.condition === c ? (c === "Sound" ? "bg-success text-white" : "bg-danger text-white") : "text-muted"}`}>
                            {c === "Sound" ? "سليم" : "تالف"}
                          </button>
                        ))}
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <Field label="سبب المرتجع" required>
          <div className="mb-2 flex flex-wrap gap-1.5">
            {presets.map((p) => <button key={p} onClick={() => setReason(p)} className={`rounded-full px-3 py-1 text-xs ${reason === p ? "bg-primary text-white" : "bg-surface-alt text-muted hover:text-fg"}`}>{p}</button>)}
          </div>
          <TextInput value={reason} onChange={(e) => setReason(e.target.value)} placeholder="أو اكتب السبب" />
        </Field>
        <p className="rounded-lg bg-info-soft px-3 py-2 text-xs text-info">السليم يعود لمخزون سيارتك بعد الاعتماد، والتالف يُعزل ولا يدخل رصيداً قابلاً للبيع. يُعكس أثر الربحية بالتكلفة الأصلية (BR-15).</p>
      </div>
    </FormModal>
  );
}

// ============================================================================
// سند القبض
// ============================================================================

export function ReceiptDocumentScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const paper = useRef<HTMLDivElement>(null);
  const openInvoice = useOpenInvoice();
  const receipt = useQuery({ queryKey: ["sales", "receipt", id], queryFn: () => salesApi.receipt(id) });
  if (receipt.isPending) return <Skeleton className="mx-auto h-[600px] max-w-[860px] !rounded-xl" />;
  if (!receipt.data) return null;
  const r = receipt.data;

  return (
    <section className="space-y-4">
      <div className="no-print mx-auto flex max-w-[860px] justify-end">
        <Button size="sm" variant="primary" icon={<Printer className="size-3.5" />} onClick={() => printElement(paper.current)}>طباعة السند</Button>
      </div>
      <Paper paperRef={paper}>
        <Stamp text="مستلم" tone="green" className="bottom-36 start-1/2" />
        <Letterhead branch={r.branchName} title="سند قبض" number={r.number} />
        <div className="my-6 grid grid-cols-1 gap-4 sm:grid-cols-[1fr_auto]">
          <div className="space-y-3 text-sm">
            <p><span className="text-muted">استلمنا من: </span><b className="text-base">{r.customerName}</b> <span dir="ltr" className="whitespace-nowrap font-mono text-xs text-muted">{r.customerCode}</span></p>
            <p><span className="text-muted">طريقة الدفع: </span><b>{r.isAutomatic ? "نقداً (سداد فوري لفاتورة نقدية)" : methodInfo[r.method].label}</b>{r.reference && <> · المرجع <span dir="ltr" className="whitespace-nowrap font-mono">{r.reference}</span></>}</p>
            <p><span className="text-muted">التاريخ: </span><b>{fmtDateTime(r.receivedAtUtc, { day: "numeric", month: "long", year: "numeric", hour: "2-digit", minute: "2-digit" })}</b></p>
            <p><span className="text-muted">المحصِّل: </span><b>{r.repName}</b></p>
            {r.notes && <p><span className="text-muted">ملاحظة: </span>{r.notes}</p>}
          </div>
          <div className="rounded-2xl border-2 border-primary px-6 py-4 text-center">
            <p className="text-xs text-muted">المبلغ</p>
            <p className="text-3xl font-black tabular-nums text-primary">{money(r.amount)}</p>
            <p className="text-xs text-muted">ريال يمني</p>
          </div>
        </div>
        <h4 className="mb-2 text-sm font-bold">التوزيع على الفواتير (BR-08: مجموعه = مبلغ السند)</h4>
        <table className="w-full text-sm">
          <thead><tr className="border-y border-line bg-surface-alt text-[11px] text-muted"><th className="py-2 ps-2 text-start font-medium">الفاتورة</th><th className="py-2 text-start font-medium">تاريخها</th><th className="py-2 text-end font-medium">إجماليها</th><th className="py-2 text-end font-medium">المسدد بهذا السند</th><th className="py-2 pe-2 text-end font-medium">رصيدها الآن</th></tr></thead>
          <tbody className="divide-y divide-line">
            {r.allocations.map((a) => (
              <tr key={a.invoiceId} className="cursor-pointer hover:bg-surface-alt" onClick={() => openInvoice({ id: a.invoiceId, number: a.invoiceNumber })}>
                <td dir="ltr" className="py-2 ps-2 text-end font-mono text-xs">{a.invoiceNumber}</td>
                <td className="py-2">{fmtDate(a.invoiceDate)}</td>
                <td className="py-2 text-end tabular-nums">{money(a.invoiceTotal)}</td>
                <td className="py-2 text-end font-bold tabular-nums">{money(a.amount)}</td>
                <td className="py-2 pe-2 text-end tabular-nums text-muted">{money(a.balanceNow)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot><tr className="border-t-2 border-line font-bold"><td colSpan={3} className="py-2 ps-2">المجموع</td><td className="py-2 text-end tabular-nums">{money(r.allocations.reduce((s, a) => s + a.amount, 0))}</td><td /></tr></tfoot>
        </table>
        <p className="mt-4 text-sm">رصيد العميل الآن: <b className="tabular-nums">{money(r.customerBalanceNow)}</b> ر.ي</p>
        <Signatures right="توقيع المحصِّل" left="توقيع العميل" />
        {paperFooter}
      </Paper>
    </section>
  );
}

// ============================================================================
// كشف حساب العميل
// ============================================================================

const kindLabel = { Invoice: "فاتورة", Receipt: "سند قبض", Return: "مرتجع", CreditNote: "إشعار دائن" } as const;

export function StatementScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const paper = useRef<HTMLDivElement>(null);
  const openInvoice = useOpenInvoice();
  const openReceipt = useOpenReceipt();
  const today = toIso(new Date());
  const [range, setRange] = useState({ from: toIso(new Date(Date.now() - 89 * 864e5)), to: today });
  const statement = useQuery({ queryKey: ["sales", "statement", id, range], queryFn: () => salesApi.statement(id, range.from, range.to) });
  const s = statement.data;
  const buckets = s ? [
    { label: "غير مستحق", value: s.aging.current, color: "var(--sr-success)" },
    { label: "1–30 يوماً", value: s.aging.days1To30, color: "#ca8a04" },
    { label: "31–60 يوماً", value: s.aging.days31To60, color: "#ea580c" },
    { label: "61–90 يوماً", value: s.aging.days61To90, color: "#dc2626" },
    { label: "أكثر من 90", value: s.aging.over90, color: "#7f1d1d" },
  ] : [];

  return (
    <section className="space-y-4">
      <div className="no-print mx-auto flex max-w-[960px] flex-wrap items-end justify-between gap-3">
        <div className="flex flex-wrap items-end gap-3">
          <Field label="من"><TextInput type="date" value={range.from} max={range.to} onChange={(e) => e.target.value && setRange((r) => ({ ...r, from: e.target.value }))} /></Field>
          <Field label="إلى"><TextInput type="date" value={range.to} min={range.from} max={today} onChange={(e) => e.target.value && setRange((r) => ({ ...r, to: e.target.value }))} /></Field>
        </div>
        <Button size="sm" variant="primary" icon={<Printer className="size-3.5" />} onClick={() => printElement(paper.current)}>طباعة الكشف</Button>
      </div>
      {statement.isPending && <Skeleton className="mx-auto h-[600px] max-w-[960px] !rounded-xl" />}
      {s && (
        <div ref={paper} className="mx-auto max-w-[960px] rounded-xl bg-surface p-8 shadow-card ring-1 ring-line">
          <Letterhead branch="كشف حساب عميل" title={s.name} number={s.code}>
            <p className="mt-1 text-xs text-muted">من {fmtDate(s.from)} إلى {fmtDate(s.to)}</p>
          </Letterhead>
          <div className="grid grid-cols-1 gap-3 py-5 sm:grid-cols-4">
            <StatBox label="الرصيد الافتتاحي" value={money(s.opening)} />
            <StatBox label="مدين (فواتير)" value={money(s.totalDebit)} />
            <StatBox label="دائن (سداد ومرتجع)" value={money(s.totalCredit)} />
            <StatBox label="الرصيد الختامي" value={money(s.closing)} strong />
          </div>
          <div className="mb-5">
            <div className="mb-2 flex justify-between text-xs text-muted"><span>أعمار الديون (من تاريخ الاستحقاق)</span><span>الحد الائتماني {money(s.creditLimit)} · {s.paymentTermDays ? `أجل ${s.paymentTermDays} يوماً` : "نقدي"}</span></div>
            <div className="flex h-3 overflow-hidden rounded-full bg-surface-alt">
              {buckets.map((b) => <div key={b.label} title={`${b.label}: ${money(b.value)}`} style={{ width: `${s.aging.total ? (b.value / s.aging.total) * 100 : 0}%`, background: b.color }} />)}
            </div>
            <div className="mt-2 grid grid-cols-5 gap-2 text-center text-[11px]">
              {buckets.map((b) => <div key={b.label}><p className="text-muted"><i className="me-1 inline-block size-2 rounded-full" style={{ background: b.color }} />{b.label}</p><p className="font-bold tabular-nums">{money(b.value)}</p></div>)}
            </div>
          </div>
          <table className="w-full text-sm">
            <thead><tr className="border-y border-line bg-surface-alt text-[11px] text-muted"><th className="py-2 ps-2 text-start font-medium">التاريخ</th><th className="py-2 text-start font-medium">المستند</th><th className="py-2 text-start font-medium">البيان</th><th className="py-2 text-end font-medium">مدين</th><th className="py-2 text-end font-medium">دائن</th><th className="py-2 pe-2 text-end font-medium">الرصيد</th></tr></thead>
            <tbody className="divide-y divide-line">
              <tr className="bg-surface-alt/50 text-muted"><td className="py-2 ps-2">{fmtDate(s.from)}</td><td colSpan={4} className="py-2">رصيد افتتاحي</td><td className="py-2 pe-2 text-end font-semibold tabular-nums">{money(s.opening)}</td></tr>
              {s.entries.map((e) => (
                <tr key={`${e.kind}-${e.documentId}`} className="cursor-pointer hover:bg-surface-alt"
                  onClick={() => (e.kind === "Invoice" ? openInvoice({ id: e.documentId, number: e.number }) : e.kind === "Receipt" ? openReceipt({ id: e.documentId, number: e.number }) : undefined)}>
                  <td className="py-2 ps-2 whitespace-nowrap">{fmtDate(e.date)}</td>
                  <td className="py-2"><span className="text-[11px] text-faint">{kindLabel[e.kind]}</span> <span dir="ltr" className="whitespace-nowrap font-mono text-xs">{e.number}</span></td>
                  <td className="py-2 text-muted">{e.description}{e.dueDate && <span className="text-[11px]"> · يستحق {fmtDate(e.dueDate)}</span>}</td>
                  <td className="py-2 text-end tabular-nums">{e.debit ? money(e.debit) : ""}</td>
                  <td className="py-2 text-end tabular-nums text-success">{e.credit ? money(e.credit) : ""}</td>
                  <td className="py-2 pe-2 text-end font-semibold tabular-nums">{money(e.balance)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot><tr className="border-t-2 border-line font-bold"><td colSpan={3} className="py-2 ps-2">الإجمالي والرصيد الختامي</td><td className="py-2 text-end tabular-nums">{money(s.totalDebit)}</td><td className="py-2 text-end tabular-nums">{money(s.totalCredit)}</td><td className="py-2 pe-2 text-end tabular-nums">{money(s.closing)}</td></tr></tfoot>
          </table>
          {s.entries.length === 0 && <p className="py-8 text-center text-sm text-faint"><FileText className="mx-auto mb-2 size-6" />لا حركات في الفترة</p>}
          <Signatures right="المحاسب" left="مصادقة العميل على الرصيد" />
          {paperFooter}
        </div>
      )}
    </section>
  );
}

function StatBox({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <div className={`rounded-xl px-4 py-3 ${strong ? "bg-primary text-white" : "bg-surface-alt"}`}>
      <p className={`text-[11px] ${strong ? "text-white/70" : "text-muted"}`}>{label}</p>
      <p className="text-lg font-bold tabular-nums">{value}</p>
    </div>
  );
}
