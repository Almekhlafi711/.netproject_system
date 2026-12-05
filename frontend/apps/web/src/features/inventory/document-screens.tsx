import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, Check, ClipboardCheck, PackageCheck, PackageOpen, Plus, Send, Truck, X } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextArea } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { askReason } from "../../components/ui/confirm";
import { formatDateTime } from "../archive/archive-api";
import { money } from "../catalog/catalog-api";
import { DocLinesTable, LinesEditor, type EditLine } from "./lines-editor";
import { countInfo, inventoryApi, kindLabels, qty, requestInfo, transferInfo, type StockCount, type StockRequest, type Transfer } from "./inventory-api";

const toLines = (lines: EditLine[]) => lines.filter((l) => l.quantity > 0).map((l) => ({ productId: l.productId, quantity: l.quantity }));

function DocCard({ children, index, accent }: { children: React.ReactNode; index: number; accent: string }) {
  return (
    <article style={stagger(index)} className="stagger overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line">
      <div className="h-1" style={{ background: accent }} />
      <div className="space-y-3 p-4">{children}</div>
    </article>
  );
}

// ============================================================================
// طلبات المخزون: المندوب يطلب ← أمين المستودع يحمّل أو يرفض.
// ============================================================================

export function RequestsScreen() {
  const { user } = useAuth();
  const canRequest = can(user, Permissions.inventory.requestCreate);
  const canLoad = can(user, Permissions.inventory.loadingExecute);
  const [status, setStatus] = useState<string>("Submitted");
  const [creating, setCreating] = useState(false);
  const [loading, setLoading] = useState<StockRequest | null>(null);
  const requests = useQuery({ queryKey: ["inventory", "requests", status], queryFn: () => inventoryApi.requests(status) });

  const reject = useAction({
    run: ({ id, reason }: { id: string; reason: string }) => inventoryApi.rejectRequest(id, reason),
    success: "رُفض الطلب",
    failure: "تعذر الرفض",
    invalidate: [["inventory"]],
  });
  const cancel = useAction({
    run: (id: string) => inventoryApi.cancelRequest(id),
    success: "أُلغي الطلب",
    failure: "تعذر الإلغاء",
    invalidate: [["inventory"]],
  });

  return (
    <section className="space-y-5">
      <PageHeader title="طلبات المخزون" breadcrumb={["المخزون", "الطلبات"]} icon={<PackageOpen className="size-5" />}
        subtitle="المندوب يطلب لسيارته، وأمين المستودع يحمّل الكميات المتاحة أو يرفض بسبب"
        actions={canRequest && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>طلب مخزون</Button>} />
      <Tabs active={status} onChange={setStatus} tabs={(Object.keys(requestInfo) as (keyof typeof requestInfo)[]).map((k) => ({ key: k, label: requestInfo[k].label }))} />

      {requests.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">{[0, 1].map((k) => <Skeleton key={k} className="h-56 !rounded-xl" />)}</div>}
      {requests.data?.length === 0 && <Card><EmptyState icon={<PackageOpen className="size-6" />} title="لا طلبات" /></Card>}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {requests.data?.map((r, i) => (
          <DocCard key={r.id} index={i} accent={r.status === "Submitted" ? "var(--sr-warning)" : r.status === "Loaded" ? "var(--sr-success)" : "var(--sr-line-strong)"}>
            <div className="flex items-start justify-between gap-2">
              <div>
                <p className="font-bold">{r.repName} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{r.number}</span></p>
                <p className="flex items-center gap-1 text-xs text-muted">{r.warehouseName} <ArrowLeft className="size-3" /> {r.vanName} · مطلوب ليوم {r.neededFor}</p>
              </div>
              <Badge tone={requestInfo[r.status].tone} dot>{requestInfo[r.status].label}</Badge>
            </div>
            <DocLinesTable lines={r.lines} mode="request" />
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
              <span>{formatDateTime(r.createdAtUtc)}{r.value !== undefined && ` · قيمة ${money(r.value)}`}</span>
              {r.handledByName && <span>{r.status === "Rejected" ? "رفضه" : "حمّله"} {r.handledByName}</span>}
            </div>
            {r.rejectReason && <p className="rounded-lg bg-danger-soft px-3 py-2 text-xs text-danger">«{r.rejectReason}»</p>}
            {r.status === "Submitted" && (
              <div className="flex gap-2">
                {canLoad && <Button size="sm" variant="primary" className="flex-1" icon={<Truck className="size-3.5" />} onClick={() => setLoading(r)}>تحميل</Button>}
                {canLoad && <Button size="sm" variant="danger" icon={<X className="size-3.5" />} onClick={async () => { const reason = await askReason({ title: "رفض طلب المخزون", confirmLabel: "رفض", danger: true, label: "سبب الرفض" }); if (reason) reject.mutate({ id: r.id, reason }); }}>رفض</Button>}
                {canRequest && r.repId === user?.id && <Button size="sm" variant="ghost" onClick={() => cancel.mutate(r.id)}>إلغاء الطلب</Button>}
              </div>
            )}
          </DocCard>
        ))}
      </div>

      <RequestModal open={creating} onClose={() => setCreating(false)} />
      <LoadModal request={loading} onClose={() => setLoading(null)} />
    </section>
  );
}

function RequestModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [lines, setLines] = useState<EditLine[]>([]);
  const [notes, setNotes] = useState("");
  useEffect(() => { if (open) { setLines([]); setNotes(""); } }, [open]);
  const save = useAction({
    run: () => inventoryApi.submitRequest(toLines(lines), notes || null),
    success: () => ["أُرسل الطلب", "سيصلك إشعار عند تحميله."],
    failure: "تعذر الإرسال",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });
  return (
    <FormModal open={open} onClose={onClose} size="lg" title="طلب مخزون لسيارتي"
      submitLabel="إرسال الطلب" submitIcon={<Send className="size-4" />} submitting={save.isPending} canSubmit={!(!toLines(lines).length)} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <LinesEditor lines={lines} onChange={setLines} />
        <Field label="ملاحظات"><TextArea value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="مثل: طلبية كبيرة لسوبرماركت حدة غداً" /></Field>
      </div>
    </FormModal>
  );
}

function LoadModal({ request, onClose }: { request: StockRequest | null; onClose: () => void }) {
  const [lines, setLines] = useState<EditLine[]>([]);
  const stock = useQuery({ queryKey: ["inventory", "balances", request?.warehouseId], queryFn: () => inventoryApi.balances(request!.warehouseId), enabled: !!request });
  const available = useMemo(() => Object.fromEntries((stock.data ?? []).map((b) => [b.productId, b.quantity])), [stock.data]);

  useEffect(() => {
    if (request) setLines(request.lines.map((l) => ({ productId: l.productId, code: l.productCode, name: l.productName, unit: "", quantity: l.quantity })));
  }, [request]);

  const save = useAction({
    run: () => inventoryApi.loadRequest(request!.id, toLines(lines)),
    success: () => ["حُمّل الطلب 🚚", "خرجت الكميات من المستودع وهي «في الطريق» حتى يؤكد المندوب استلامها."],
    failure: "تعذر التحميل",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={!!request} onClose={onClose} size="lg" title={`تحميل ${request?.number ?? ""} — ${request?.repName ?? ""}`}
      submitLabel="تأكيد التحميل" submitIcon={<Truck className="size-4" />} submitting={save.isPending} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <p className="mb-3 text-sm text-muted">عدّل الكمية المحمّلة فعلاً إن كان المتاح أقل من المطلوب. لا يُحمَّل أكثر من المطلوب.</p>
      <LinesEditor lines={lines} onChange={setLines} available={available} />
    </FormModal>
  );
}

// ============================================================================
// التحويلات: «في الطريق» ← استلام مطابق، أو بفروق تنتظر الاعتماد.
// ============================================================================

export function TransfersScreen() {
  const { user } = useAuth();
  const [status, setStatus] = useState<string>("InTransit");
  const [creating, setCreating] = useState(false);
  const [receiving, setReceiving] = useState<Transfer | null>(null);
  const transfers = useQuery({ queryKey: ["inventory", "transfers", status], queryFn: () => inventoryApi.transfers(status) });
  const settle = useAction({
    run: (id: string) => inventoryApi.settle(id),
    success: () => ["اعتُمدت الفروق", "أُغلق التحويل بفروقه الموثقة."],
    failure: "تعذر الاعتماد",
    invalidate: [["inventory"]],
  });

  return (
    <section className="space-y-5">
      <PageHeader title="التحويلات والاستلام" breadcrumb={["المخزون", "التحويلات"]} icon={<Truck className="size-5" />}
        subtitle="«في الطريق» حالة مسؤولية: خرجت الكمية من المصدر ولم تدخل الوجهة بعد"
        actions={can(user, Permissions.inventory.transferExecute) && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>تحويل جديد</Button>} />
      <Tabs active={status} onChange={setStatus} tabs={(Object.keys(transferInfo) as (keyof typeof transferInfo)[]).map((k) => ({ key: k, label: transferInfo[k].label }))} />

      {transfers.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">{[0, 1].map((k) => <Skeleton key={k} className="h-56 !rounded-xl" />)}</div>}
      {transfers.data?.length === 0 && <Card><EmptyState icon={<Truck className="size-6" />} title="لا تحويلات" /></Card>}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {transfers.data?.map((t, i) => (
          <DocCard key={t.id} index={i} accent={t.status === "InTransit" ? "var(--sr-warning)" : t.status === "PendingVariance" ? "var(--sr-danger)" : "var(--sr-success)"}>
            <div className="flex items-start justify-between gap-2">
              <div>
                <p className="font-bold">{kindLabels[t.kind]} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{t.number}</span></p>
                <p className="flex items-center gap-1 text-sm">{t.fromName} <ArrowLeft className="size-3.5 text-faint" /> {t.toName}</p>
              </div>
              <Badge tone={transferInfo[t.status].tone} dot>{transferInfo[t.status].label}</Badge>
            </div>
            <DocLinesTable lines={t.lines} mode="transfer" />
            <div className="flex flex-wrap justify-between gap-2 text-xs text-muted">
              <span>أرسله {t.dispatchedByName} · {formatDateTime(t.dispatchedAtUtc)}</span>
              <span>{t.value !== undefined && `قيمة ${money(t.value)}`}{t.variance > 0 && <b className="ms-1 text-danger">· نقص {qty(t.variance)}</b>}</span>
            </div>
            {t.receiveNote && <p className="rounded-lg bg-surface-alt px-3 py-2 text-xs">ملاحظة الاستلام: «{t.receiveNote}» — {t.receivedByName}</p>}
            {t.canReceive && <Button size="sm" variant="primary" icon={<PackageCheck className="size-3.5" />} onClick={() => setReceiving(t)}>تأكيد الاستلام</Button>}
            {t.canSettle && <Button size="sm" variant="primary" icon={<Check className="size-3.5" />} loading={settle.isPending} onClick={() => settle.mutate(t.id)}>اعتماد الفروق</Button>}
          </DocCard>
        ))}
      </div>

      <TransferModal open={creating} onClose={() => setCreating(false)} />
      <ReceiveModal transfer={receiving} onClose={() => setReceiving(null)} />
    </section>
  );
}

function TransferModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [lines, setLines] = useState<EditLine[]>([]);
  const locations = useQuery({ queryKey: ["inventory", "locations"], queryFn: inventoryApi.locations, enabled: open });
  const stock = useQuery({ queryKey: ["inventory", "balances", from], queryFn: () => inventoryApi.balances(from), enabled: open && !!from });
  const available = useMemo(() => Object.fromEntries((stock.data ?? []).map((b) => [b.productId, b.quantity])), [stock.data]);
  useEffect(() => { if (open) { setFrom(""); setTo(""); setLines([]); } }, [open]);

  const save = useAction({
    run: () => inventoryApi.createTransfer({ fromLocationId: from, toLocationId: to, lines: toLines(lines) }),
    success: () => ["أُرسل التحويل", "الكميات «في الطريق» حتى تأكيد استلامها."],
    failure: "تعذر التحويل",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });
  const options = (locations.data ?? []).map((l) => ({ value: l.id, label: l.name }));

  return (
    <FormModal open={open} onClose={onClose} size="lg" title="تحويل مخزون"
      submitLabel="إرسال" submitIcon={<Send className="size-4" />} submitting={save.isPending} canSubmit={!(!from || !to || from === to || !toLines(lines).length)} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-[1fr_auto_1fr]">
          <Field label="من"><SelectInput value={from} onChange={(e) => setFrom(e.target.value)} placeholder="المصدر" options={options} /></Field>
          <ArrowLeft className="mb-3 hidden size-5 text-faint sm:block" />
          <Field label="إلى"><SelectInput value={to} onChange={(e) => setTo(e.target.value)} placeholder="الوجهة" options={options.filter((o) => o.value !== from)} /></Field>
        </div>
        {from && <LinesEditor lines={lines} onChange={setLines} available={available} restrictTo={Object.keys(available)} />}
      </div>
    </FormModal>
  );
}

function ReceiveModal({ transfer, onClose }: { transfer: Transfer | null; onClose: () => void }) {
  const [lines, setLines] = useState<EditLine[]>([]);
  const [note, setNote] = useState("");
  useEffect(() => {
    if (transfer) { setLines(transfer.lines.map((l) => ({ productId: l.productId, code: l.productCode, name: l.productName, unit: "", quantity: l.quantity }))); setNote(""); }
  }, [transfer]);
  const sent = Object.fromEntries((transfer?.lines ?? []).map((l) => [l.productId, l.quantity]));
  const short = lines.some((l) => l.quantity < (sent[l.productId] ?? 0));

  const save = useAction({
    run: () => inventoryApi.receive(transfer!.id, lines.map((l) => ({ productId: l.productId, quantity: l.quantity })), note || null),
    success: (status) => [status === "Received" ? "استُلم مطابقاً ✓" : "استُلم بنقص", status === "Received" ? "دخلت الكميات رصيدك." : "دخل المستلم رصيدك، والفرق بانتظار اعتماد مشرف."],
    failure: "تعذر الاستلام",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={!!transfer} onClose={onClose} size="lg" title={`استلام ${transfer?.number ?? ""}`}
      submitLabel="تأكيد الاستلام" submitIcon={<PackageCheck className="size-4" />} submitting={save.isPending} canSubmit={!(short && !note.trim())} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <p className="text-sm text-muted">عدّ ما وصلك فعلاً. «المتاح» هنا هو المرسل؛ إن كان المستلم أقل اذكر السبب.</p>
        <LinesEditor lines={lines} onChange={setLines} available={sent} restrictTo={Object.keys(sent)} />
        {short && <Field label="سبب النقص" required><TextArea value={note} onChange={(e) => setNote(e.target.value)} placeholder="مثل: كرتون تالف، نقص في التحميل…" /></Field>}
      </div>
    </FormModal>
  );
}

// ============================================================================
// الجرد: عدّ أعمى ← اعتماد من شخص آخر ← حركة تسوية لكل فرق.
// ============================================================================

export function CountsScreen() {
  const { user } = useAuth();
  const canCount = can(user, Permissions.inventory.countPerform);
  const [status, setStatus] = useState<string>("Submitted");
  const [counting, setCounting] = useState(false);
  const counts = useQuery({ queryKey: ["inventory", "counts", status], queryFn: () => inventoryApi.counts(status) });
  const review = useAction({
    run: ({ id, approve, note }: { id: string; approve: boolean; note?: string }) => inventoryApi.reviewCount(id, approve, note),
    success: (_, v) => [v.approve ? "اعتُمد الجرد" : "رُفض الجرد", v.approve ? "رُحّلت حركة تسوية مستقلة لكل فرق (BR-09)." : undefined],
    failure: "تعذر التنفيذ",
    invalidate: [["inventory"]],
  });

  return (
    <section className="space-y-5">
      <PageHeader title="الجرد والتسويات" breadcrumb={["المخزون", "الجرد"]} icon={<ClipboardCheck className="size-5" />}
        subtitle="العدّ أعمى: العادّ لا يرى رصيد النظام، والفرق يعتمده شخص آخر (BR-02)"
        actions={canCount && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCounting(true)}>جرد سيارتي</Button>} />
      <Tabs active={status} onChange={setStatus} tabs={(Object.keys(countInfo) as (keyof typeof countInfo)[]).map((k) => ({ key: k, label: countInfo[k].label }))} />
      {counts.isPending && <Skeleton className="h-56 !rounded-xl" />}
      {counts.data?.length === 0 && <Card><EmptyState icon={<ClipboardCheck className="size-6" />} title="لا جرد" /></Card>}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {counts.data?.map((c: StockCount, i) => (
          <DocCard key={c.id} index={i} accent={c.status === "Submitted" ? "var(--sr-warning)" : c.status === "Approved" ? "var(--sr-success)" : "var(--sr-danger)"}>
            <div className="flex items-start justify-between gap-2">
              <div>
                <p className="font-bold">{c.locationName} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{c.number}</span></p>
                <p className="text-xs text-muted">عدّه {c.countedByName} · {formatDateTime(c.countedAtUtc)}</p>
              </div>
              <Badge tone={countInfo[c.status].tone} dot>{countInfo[c.status].label}</Badge>
            </div>
            <DocLinesTable lines={c.lines} mode="count" />
            {(c.differences > 0 || c.status !== "Submitted") && (
              <p className={`rounded-lg px-3 py-2 text-xs font-semibold ${(c.varianceValue ?? 0) < 0 ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>
                {c.differences} فرق{c.varianceValue !== undefined && ` · قيمة الفرق ${money(c.varianceValue)} ر.ي`}
              </p>
            )}
            {c.reviewNote && <p className="text-xs text-muted">{c.reviewedByName}: «{c.reviewNote}»</p>}
            {c.canReview && (
              <div className="flex gap-2">
                <Button size="sm" variant="primary" className="flex-1" icon={<Check className="size-3.5" />} onClick={() => review.mutate({ id: c.id, approve: true })}>اعتماد وترحيل التسوية</Button>
                <Button size="sm" variant="danger" icon={<X className="size-3.5" />} onClick={async () => { const note = await askReason({ title: "رفض الجرد وإعادته", message: "يُعاد الجرد للمندوب ليعدّه من جديد.", confirmLabel: "رفض وإعادة", danger: true, label: "سبب الرفض" }); if (note) review.mutate({ id: c.id, approve: false, note }); }}>رفض</Button>
              </div>
            )}
          </DocCard>
        ))}
      </div>
      <CountModal open={counting} onClose={() => setCounting(false)} />
    </section>
  );
}

function CountModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const van = useQuery({ queryKey: ["inventory", "my-van"], queryFn: inventoryApi.myVan, enabled: open });
  const [lines, setLines] = useState<EditLine[]>([]);
  // العدّ الأعمى: نعرض أصناف السيارة بلا كمياتها، ويبدأ كل سطر من صفر
  useEffect(() => {
    if (open && van.data) setLines(van.data.stock.map((b) => ({ productId: b.productId, code: b.productCode, name: b.productName, unit: b.unit, quantity: 0 })));
  }, [open, van.data]);

  const save = useAction({
    run: () => inventoryApi.submitCount(lines.map((l) => ({ productId: l.productId, quantity: l.quantity }))),
    success: () => ["سُلّم الجرد", "سيراجعه مشرفك ويعتمد الفروق."],
    failure: "تعذر التسليم",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={open} onClose={onClose} size="lg" title="جرد سيارتي (عدّ أعمى)"
      submitLabel="تسليم الجرد" submitIcon={<ClipboardCheck className="size-4" />} submitting={save.isPending} canSubmit={lines.length > 0} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <p className="mb-3 rounded-lg bg-info-soft px-3 py-2 text-sm text-info">اعدد ما في سيارتك فعلاً وأدخله. لا يظهر لك رصيد النظام حتى لا يتأثر العدّ.</p>
      {van.isPending ? <Skeleton className="h-40" /> : <LinesEditor lines={lines} onChange={setLines} />}
    </FormModal>
  );
}
