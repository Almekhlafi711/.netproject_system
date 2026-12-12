import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  AlarmClock, Banknote, Check, CircleDollarSign, FileText, Hourglass, Landmark, Plus, ReceiptText, RotateCcw, Scale, ShieldAlert, ShoppingCart,
  TrendingDown, Undo2, Users, X,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, fmtRelative } from "../../lib/format";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SearchInput, SelectInput, StatusBadge, TextInput } from "../../components/ui/fields";
import { DateRangeFields, ListSearch } from "../../components/ui/list-tools";
import { FilterMenu } from "../../components/ui/popover";
import { Segmented } from "../../components/ui/segmented";
import { useListState } from "../../lib/use-list-state";
import { Modal, Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { ReasonModal } from "./documents";
import { collectRequest, useCollect, useOpenInvoice, useOpenPos, useOpenReceipt, useOpenStatement } from "./sales-nav";
import {
  decisionText, invoiceStatusInfo, methodInfo, money, sum, newDocumentId, newIdempotencyKey, paymentInfo, pct, qty, reasonsOf, returnStatusInfo, salesApi, type InvoiceRow,
  type OpenInvoice, type PaymentMethod, type ReceiptRow, type ReceivableRow,
} from "./sales-api";

// ============================================================================
// الفواتير
// ============================================================================

const settlementTabs = [
  { value: "", label: "الكل" },
  { value: "Open", label: "مفتوحة" },
  { value: "Overdue", label: "متأخرة" },
  { value: "Paid", label: "مسددة" },
] as const;

const invoiceFilters = { settlement: "", status: "", payment: "", from: "", to: "" };
const secondaryInvoiceFilters = ["status", "payment", "from", "to"] as const;

/** جدول الفواتير (يُستخدم في شاشة الفواتير وفي ملف العميل 360). */
export function InvoicesTable({ customerId, compact }: { customerId?: string; compact?: boolean }) {
  const { user } = useAuth();
  const openInvoice = useOpenInvoice();
  const list = useListState(invoiceFilters);
  const { page, filters: f, query } = list;
  const result = useQuery({
    queryKey: ["sales", "invoices", { page, ...f, query, customerId }],
    queryFn: () => salesApi.invoices({ page, settlement: f.settlement, status: f.status, payment: f.payment, from: f.from, to: f.to, search: query, customerId }),
    placeholderData: (p) => p,
  });
  const d = result.data;

  // المندوب يرى فواتيره فقط فلا معنى لعمود المندوب عنده، والسداد يُقرأ من عمود المتبقي (شريط + تاريخ الاستحقاق)
  const columns: Column<InvoiceRow>[] = [
    {
      key: "number", header: "الفاتورة", value: (i) => i.number ?? "",
      render: (i) => (
        <div className="space-y-0.5">
          <p dir="ltr" className="whitespace-nowrap text-end font-mono text-xs font-semibold">{i.number ?? "— مسودة —"}</p>
          {i.status !== "Posted" && <StatusBadge map={invoiceStatusInfo} value={i.status} />}
        </div>
      ),
    },
    { key: "date", header: "التاريخ", value: (i) => i.invoiceDate, render: (i) => <span className="whitespace-nowrap text-muted">{fmtDate(i.invoiceDate)}</span> },
    { key: "customer", header: "العميل", value: (i) => i.customerName, hidden: !!customerId, render: (i) => <span className="font-semibold">{i.customerName}</span> },
    { key: "rep", header: "المندوب", value: (i) => i.repName, hidden: compact || user?.scopeLevel === "Own", mobile: false, render: (i) => i.repName },
    { key: "pay", header: "الدفع", value: (i) => paymentInfo[i.paymentType].label, hidden: true, render: (i) => <StatusBadge map={paymentInfo} value={i.paymentType} dot={false} /> },
    {
      key: "total", header: "الإجمالي", value: (i) => i.total,
      render: (i) => <span className="whitespace-nowrap tabular-nums"><b>{money(i.total)}</b><span className="ms-1.5 text-[11px] text-faint">{paymentInfo[i.paymentType].label}</span></span>,
    },
    {
      key: "balance", header: "المتبقي", value: (i) => i.balance,
      render: (i) => {
        if (i.status !== "Posted") return <span className="text-faint">—</span>;
        if (i.balance <= 0) return <Badge tone="green">مسددة</Badge>;
        const ratio = i.total ? Math.min(1, (i.paid + i.returned) / i.total) : 0;
        return (
          <div className="w-32">
            <p className={`font-bold tabular-nums ${i.overdue ? "text-danger" : ""}`}>{money(i.balance)}</p>
            <div className="my-1 h-1 overflow-hidden rounded-full bg-surface-alt"><div className={`h-full rounded-full ${i.overdue ? "bg-danger" : "bg-warning"}`} style={{ width: `${ratio * 100}%` }} /></div>
            <p className="text-[10px] text-muted">{i.overdue ? "متأخرة منذ" : "تستحق"} {fmtDate(i.dueDate)}</p>
          </div>
        );
      },
    },
  ];

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard label="عدد الفواتير" value={d ? d.totalCount : "…"} icon={<FileText className="size-5" />} />
        <StatCard label="إجمالي المبيعات" value={d ? sum(d.sumTotal) : "…"} hint="ر.ي" icon={<CircleDollarSign className="size-5" />} tone="info" />
        <StatCard label="المتبقي على العملاء" value={d ? sum(d.sumBalance) : "…"} hint="ر.ي" icon={<Scale className="size-5" />} tone="warning" onClick={() => list.set("settlement", "Open")} />
        <StatCard label="متأخر السداد" value={d ? sum(d.sumOverdue) : "…"} hint="ر.ي" icon={<AlarmClock className="size-5" />} tone="danger" onClick={() => list.set("settlement", "Overdue")} />
      </div>
      <DataTable columns={columns} rows={d?.items} rowKey={(i) => i.id} total={d?.totalCount} page={page} pageSize={list.pageSize} onPageChange={list.setPage}
        isLoading={result.isPending} error={result.error ? errorMessage(result.error) : null} onRowOpen={(i) => openInvoice({ id: i.id, number: i.number, customerName: i.customerName })}
        emptyText="لا فواتير مطابقة." exportName="invoices" quickSearch={false}
        filters={<>
          <Segmented options={settlementTabs} value={f.settlement} onChange={(v) => list.set("settlement", v)} aria-label="حالة السداد" />
          <ListSearch list={list} placeholder="رقم فاتورة أو عميل…" />
          <FilterMenu active={list.activeCount([...secondaryInvoiceFilters])} onClear={() => list.reset([...secondaryInvoiceFilters])}>
            <Field label="حالة الفاتورة">
              <SelectInput value={f.status} onChange={(e) => list.set("status", e.target.value)} placeholder="كل الحالات"
                options={Object.entries(invoiceStatusInfo).map(([k, v]) => ({ value: k, label: v.label }))} />
            </Field>
            <Field label="طريقة الدفع">
              <Segmented full options={[{ value: "", label: "الكل" }, ...Object.entries(paymentInfo).map(([k, v]) => ({ value: k, label: v.label }))]}
                value={f.payment} onChange={(v) => list.set("payment", v)} />
            </Field>
            <DateRangeFields from={f.from} to={f.to} onChange={(r) => { list.set("from", r.from); list.set("to", r.to); }} />
          </FilterMenu>
        </>} />
    </div>
  );
}

export function InvoicesScreen() {
  const { user } = useAuth();
  const openPos = useOpenPos();
  return (
    <section className="space-y-5">
      <PageHeader title="فواتير المبيعات" breadcrumb={["المبيعات", "الفواتير"]} icon={<FileText className="size-5" />}
        subtitle="كل فاتورة برقم رسمي من الخادم، لا تُعدَّل بعد ترحيلها (BR-07)، ويتتبع رصيدها التحصيل والمرتجعات"
        actions={can(user, Permissions.sales.invoiceCreate) && <Button variant="primary" icon={<ShoppingCart className="size-4" />} onClick={openPos}>فاتورة جديدة</Button>} />
      <InvoicesTable />
    </section>
  );
}

// ============================================================================
// التحصيل
// ============================================================================

const receiptFilters = { method: "", automatic: false };

export function CollectionsScreen() {
  const { user } = useAuth();
  const openReceipt = useOpenReceipt();
  const list = useListState(receiptFilters);
  const { page, filters: f, query } = list;
  const [modal, setModal] = useState<{ customerId?: string; customerName?: string; invoiceId?: string } | null>(null);
  collectRequest.useHandler((target) => setModal(target));

  const result = useQuery({
    queryKey: ["sales", "receipts", { page, ...f, query }],
    queryFn: () => salesApi.receipts({ page, method: f.method, includeAutomatic: f.automatic, search: query }),
    placeholderData: (p) => p,
  });
  const d = result.data;
  const columns: Column<ReceiptRow>[] = [
    { key: "number", header: "السند", value: (r) => r.number, render: (r) => <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-semibold">{r.number}</span> },
    { key: "at", header: "التاريخ", value: (r) => r.receivedAtUtc, render: (r) => <span className="whitespace-nowrap text-muted">{fmtDateTime(r.receivedAtUtc)}</span> },
    { key: "customer", header: "العميل", value: (r) => r.customerName, render: (r) => <span className="font-semibold">{r.customerName}</span> },
    { key: "rep", header: "المحصِّل", value: (r) => r.repName, hidden: user?.scopeLevel === "Own", mobile: false, render: (r) => r.repName },
    {
      key: "method", header: "الطريقة", value: (r) => methodInfo[r.method].label,
      render: (r) => r.isAutomatic ? <Badge tone="slate">فوري لفاتورة نقدية</Badge>
        : <span>{methodInfo[r.method].label}{r.reference && <span dir="ltr" className="block whitespace-nowrap font-mono text-[10px] text-faint">{r.reference}</span>}</span>,
    },
    { key: "inv", header: "الفواتير", value: (r) => r.invoices, hidden: true, render: (r) => <span className="tabular-nums">{r.invoices}</span> },
    { key: "amount", header: "المبلغ", value: (r) => r.amount, render: (r) => <span className="font-bold tabular-nums text-success">{money(r.amount)}</span> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="التحصيل وسندات القبض" breadcrumb={["المبيعات", "التحصيل"]} icon={<ReceiptText className="size-5" />}
        subtitle="كل سند يُوزَّع على فواتير العميل، ومجموع التوزيع يساوي مبلغ السند بالضبط (BR-08)"
        actions={can(user, Permissions.sales.collectionCreate) && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setModal({})}>سند قبض</Button>} />
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
        <StatCard label="عدد السندات" value={d ? d.totalCount : "…"} icon={<ReceiptText className="size-5" />} />
        <StatCard label="إجمالي المحصَّل" value={d ? sum(d.sumAmount) : "…"} hint="ر.ي" icon={<CircleDollarSign className="size-5" />} tone="success" />
        <StatCard label="منه نقداً" value={d ? sum(d.sumCash) : "…"} hint="يدخل نقدية عهدة المندوب" icon={<Banknote className="size-5" />} tone="warning" />
      </div>
      <DataTable columns={columns} rows={d?.items} rowKey={(r) => r.id} total={d?.totalCount} page={page} pageSize={list.pageSize} onPageChange={list.setPage}
        isLoading={result.isPending} error={result.error ? errorMessage(result.error) : null} onRowOpen={(r) => openReceipt(r)} emptyText="لا سندات." exportName="receipts"
        quickSearch={false}
        filters={<>
          <ListSearch list={list} placeholder="رقم سند، عميل، رقم شيك…" />
          <FilterMenu active={list.activeCount(["method", "automatic"])} onClear={() => list.reset()}>
            <Field label="طريقة الدفع">
              <SelectInput value={f.method} onChange={(e) => list.set("method", e.target.value)} placeholder="كل الطرق"
                options={Object.entries(methodInfo).map(([k, v]) => ({ value: k, label: v.label }))} />
            </Field>
            <label className="flex items-center gap-2 text-sm text-fg">
              <input type="checkbox" checked={f.automatic} onChange={(e) => list.set("automatic", e.target.checked)} className="size-4 accent-[var(--sr-primary)]" />
              تضمين السداد الفوري للفواتير النقدية
            </label>
          </FilterMenu>
        </>} />
      <ReceiptModal target={modal} onClose={() => setModal(null)} />
    </section>
  );
}

/**
 * سند قبض جديد: العميل ← المبلغ والطريقة ← التوزيع (تلقائي الأقدم استحقاقاً أولاً، أو يدوي) ← مطابقة كاملة (BR-08).
 */
function ReceiptModal({ target, onClose }: { target: { customerId?: string; customerName?: string; invoiceId?: string } | null; onClose: () => void }) {
  const openReceipt = useOpenReceipt();
  const [customer, setCustomer] = useState<{ id: string; name: string } | null>(null);
  const [search, setSearch] = useState("");
  const [amount, setAmount] = useState(0);
  const [method, setMethod] = useState<PaymentMethod>("Cash");
  const [reference, setReference] = useState("");
  const [manual, setManual] = useState<Record<string, number> | null>(null);
  // هوية السند ثابتة طوال هذا السند وإعاداته، وتتجدد مع كل سند جديد (F7.1)
  const [documentId, setDocumentId] = useState(newDocumentId);

  useEffect(() => {
    if (!target) return;
    setCustomer(target.customerId ? { id: target.customerId, name: target.customerName ?? "" } : null);
    setSearch(""); setMethod("Cash"); setReference(""); setManual(null); setAmount(0); setDocumentId(newDocumentId());
  }, [target]);

  const debtors = useQuery({ queryKey: ["sales", "receivables", "picker"], queryFn: () => salesApi.receivables(), enabled: !!target && !customer });
  const open = useQuery({ queryKey: ["sales", "open-invoices", customer?.id], queryFn: () => salesApi.openInvoices(customer!.id), enabled: !!customer });
  const invoices = useMemo(() => open.data?.invoices ?? [], [open.data]);
  const debt = invoices.reduce((s, i) => s + i.balance, 0);

  // المبلغ الافتراضي: رصيد الفاتورة المطلوبة، وإلا كامل الذمة
  useEffect(() => {
    if (!open.data) return;
    const preset = target?.invoiceId ? invoices.find((i) => i.id === target.invoiceId) : undefined;
    setAmount(preset ? preset.balance : debt);
    setManual(preset ? { [preset.id]: preset.balance } : null);
  }, [open.data]); // eslint-disable-line react-hooks/exhaustive-deps

  const auto = useMemo(() => fifo(invoices, amount), [invoices, amount]);
  const allocation = manual ?? auto;
  const allocated = Object.values(allocation).reduce((s, v) => s + v, 0);
  const matches = Math.round(allocated * 100) === Math.round(amount * 100) && amount > 0;
  const key = useMemo(() => newIdempotencyKey(), [documentId, customer?.id, amount, method, reference, JSON.stringify(allocation)]); // eslint-disable-line react-hooks/exhaustive-deps

  const save = useAction({
    run: () => salesApi.createReceipt({
      documentId, customerId: customer!.id, amount, method, reference: reference || null,
      allocations: Object.entries(allocation).filter(([, v]) => v > 0).map(([invoiceId, v]) => ({ invoiceId, amount: v })),
    }, key),
    success: (r) => [`رُحّل سند القبض ${r.number}`, "خُفّضت ذمة العميل وحُدّثت حالة فواتيره."],
    failure: "تعذر ترحيل السند",
    invalidate: [["sales"]],
    onSuccess: (r) => {
      onClose();
      openReceipt(r);
    },
  });

  const filteredDebtors = (debtors.data?.rows ?? []).filter((r) => !search.trim() || r.name.includes(search.trim()) || r.code.includes(search.trim().toUpperCase()));

  return (
    <Modal open={!!target} onClose={onClose} size="lg" title={customer ? `سند قبض — ${customer.name || open.data?.customerName || ""}` : "سند قبض: اختر العميل"}
      footer={customer && <>
        <Button onClick={onClose}>إلغاء</Button>
        <Button variant="primary" icon={<Check className="size-4" />} loading={save.isPending} disabled={!matches || (method !== "Cash" && !reference.trim())} onClick={() => save.mutate()}>ترحيل السند · {money(amount)}</Button>
      </>}>
      {!customer ? (
        <div className="space-y-3">
          <SearchInput value={search} onChange={setSearch} placeholder="ابحث عن عميل عليه ذمة…" />
          {debtors.isPending && <Skeleton className="h-40" />}
          <ul className="max-h-80 divide-y divide-line overflow-auto rounded-xl ring-1 ring-line">
            {filteredDebtors.map((r) => (
              <li key={r.customerId}>
                <button onClick={() => setCustomer({ id: r.customerId, name: r.name })} className="flex w-full items-center gap-3 px-3 py-2.5 text-start hover:bg-surface-alt">
                  <span className="min-w-0 flex-1"><span className="block text-sm font-semibold">{r.name}</span><span className="text-[11px] text-muted">{r.openInvoices} فاتورة مفتوحة{r.maxDaysOverdue > 0 && ` · متأخر ${r.maxDaysOverdue} يوماً`}</span></span>
                  <b className={`tabular-nums ${r.maxDaysOverdue > 0 ? "text-danger" : ""}`}>{money(r.balance)}</b>
                </button>
              </li>
            ))}
            {!debtors.isPending && filteredDebtors.length === 0 && <li className="p-6 text-center text-sm text-faint">لا عملاء عليهم ذمم</li>}
          </ul>
        </div>
      ) : open.isPending ? <Skeleton className="h-60" /> : invoices.length === 0 ? (
        <EmptyState icon={<Check className="size-6" />} title="لا ذمة على العميل" description="كل فواتيره مسددة." />
      ) : (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-[1fr_auto]">
            <Field label={`المبلغ المستلم (الذمة ${money(debt)})`}>
              <TextInput type="number" min={0} max={debt} value={amount} onChange={(e) => { setAmount(Math.min(debt, Math.max(0, Number(e.target.value) || 0))); setManual(null); }} className="!text-lg !font-bold" />
            </Field>
            <Field label="طريقة الدفع">
              <div className="flex rounded-lg bg-surface-alt p-0.5">
                {(Object.keys(methodInfo) as PaymentMethod[]).map((m) => (
                  <button key={m} onClick={() => setMethod(m)} className={`flex items-center gap-1.5 rounded-md px-3 py-2 text-sm font-medium ${method === m ? "bg-surface shadow-sm" : "text-muted"}`}>
                    {m === "Cash" ? <Banknote className="size-4" /> : m === "Cheque" ? <FileText className="size-4" /> : <Landmark className="size-4" />}{methodInfo[m].label}
                  </button>
                ))}
              </div>
            </Field>
          </div>
          {method !== "Cash" && <Field label={method === "Cheque" ? "رقم الشيك" : "مرجع الحوالة"} required><TextInput dir="ltr" value={reference} onChange={(e) => setReference(e.target.value)} /></Field>}

          <div className="overflow-hidden rounded-xl ring-1 ring-line">
            <div className="flex items-center justify-between bg-surface-alt px-3 py-2 text-xs">
              <span className="font-semibold">التوزيع على الفواتير {manual ? "(يدوي)" : "(تلقائي: الأقدم استحقاقاً أولاً)"}</span>
              {manual && <button onClick={() => setManual(null)} className="text-primary hover:underline">عودة للتلقائي</button>}
            </div>
            <table className="w-full text-sm">
              <tbody className="divide-y divide-line">
                {invoices.map((i) => (
                  <tr key={i.id} className={allocation[i.id] ? "bg-success-soft/30" : ""}>
                    <td className="px-3 py-2"><p dir="ltr" className="text-end font-mono text-xs font-semibold">{i.number}</p><p className="text-[11px] text-muted">{fmtDate(i.invoiceDate)}</p></td>
                    <td className="px-3 py-2 text-xs">{i.daysOverdue > 0 ? <Badge tone="red">متأخرة {i.daysOverdue} يوماً</Badge> : <span className="text-muted">تستحق {fmtDate(i.dueDate)}</span>}</td>
                    <td className="px-3 py-2 text-end tabular-nums">{money(i.balance)}</td>
                    <td className="w-36 px-3 py-2">
                      <TextInput type="number" min={0} max={i.balance} value={allocation[i.id] ?? 0}
                        onChange={(e) => setManual({ ...allocation, [i.id]: Math.min(i.balance, Math.max(0, Number(e.target.value) || 0)) })}
                        className="!py-1.5 text-center" aria-label={`توزيع على ${i.number}`} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className={`flex items-center justify-between rounded-lg px-3 py-2 text-sm font-semibold ${matches ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
            <span>{matches ? "التوزيع مطابق لمبلغ السند ✓" : "مجموع التوزيع لا يساوي المبلغ (BR-08)"}</span>
            <span className="tabular-nums">{money(allocated)} / {money(amount)}</span>
          </div>
        </div>
      )}
    </Modal>
  );
}

function fifo(invoices: OpenInvoice[], amount: number): Record<string, number> {
  const out: Record<string, number> = {};
  let rest = amount;
  for (const i of invoices) {
    if (rest <= 0) break;
    const take = Math.min(rest, i.balance);
    out[i.id] = Math.round(take * 100) / 100;
    rest -= take;
  }
  return out;
}

// ============================================================================
// الذمم وأعمار الديون
// ============================================================================

const agingBuckets = [
  { key: "current", label: "غير مستحق", color: "var(--sr-success)" },
  { key: "days1To30", label: "1–30", color: "#ca8a04" },
  { key: "days31To60", label: "31–60", color: "#ea580c" },
  { key: "days61To90", label: "61–90", color: "#dc2626" },
  { key: "over90", label: "+90", color: "#7f1d1d" },
] as const;

export function ReceivablesScreen() {
  const openStatement = useOpenStatement();
  const collect = useCollect();
  const { user } = useAuth();
  const [search, setSearch] = useState("");
  const [submitted, setSubmitted] = useState("");
  const [onlyOverdue, setOnlyOverdue] = useState(false);
  const [page, setPage] = useState(1);
  const report = useQuery({ queryKey: ["sales", "receivables", submitted, onlyOverdue], queryFn: () => salesApi.receivables(submitted, onlyOverdue) });
  const r = report.data;
  const total = r?.totals.total ?? 0;

  const columns: Column<ReceivableRow>[] = [
    { key: "name", header: "العميل", value: (x) => x.name, render: (x) => <div><p className="text-sm font-semibold">{x.name}</p><p className="text-[11px] text-muted">{x.repName}</p></div> },
    {
      key: "limit", header: "استخدام الحد", value: (x) => x.utilization,
      render: (x) => (
        <div className="w-28">
          <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className={`h-full rounded-full ${x.utilization > 100 ? "bg-danger" : x.utilization > 80 ? "bg-warning" : "bg-primary"}`} style={{ width: `${Math.min(100, x.utilization)}%` }} /></div>
          <p className="mt-0.5 text-[10px] text-muted tabular-nums">{pct(x.utilization)} من {money(x.creditLimit)}</p>
        </div>
      ),
    },
    { key: "balance", header: "الرصيد", value: (x) => x.balance, render: (x) => <b className="tabular-nums">{money(x.balance)}</b> },
    ...agingBuckets.map((b) => ({
      key: b.key, header: b.label, value: (x: ReceivableRow) => x[b.key],
      render: (x: ReceivableRow) => x[b.key] > 0
        ? <span className="rounded-md px-1.5 py-0.5 text-xs font-semibold tabular-nums" style={{ background: `color-mix(in oklab, ${b.color} 14%, transparent)`, color: b.color }}>{money(x[b.key])}</span>
        : <span className="text-faint">—</span>,
    })),
    { key: "days", header: "أقدم تأخر", value: (x) => x.maxDaysOverdue, render: (x) => x.maxDaysOverdue > 0 ? <Badge tone={x.maxDaysOverdue > 60 ? "red" : "amber"}>{x.maxDaysOverdue} يوماً</Badge> : <span className="text-faint">—</span> },
    { key: "last", header: "آخر سداد", value: (x) => x.lastReceipt ?? "", render: (x) => <span className="text-xs text-muted">{x.lastReceipt ? fmtRelative(x.lastReceipt) : "لم يسدد"}</span> },
    {
      key: "act", header: "", isAction: true,
      render: (x) => (
        <div className="flex gap-1">
          <Button size="sm" variant="ghost" icon={<FileText className="size-3.5" />} onClick={() => openStatement({ id: x.customerId, name: x.name })}>كشف</Button>
          {can(user, Permissions.sales.collectionCreate) && <Button size="sm" variant="ghost" icon={<ReceiptText className="size-3.5" />} onClick={() => collect({ customerId: x.customerId, customerName: x.name })}>تحصيل</Button>}
        </div>
      ),
    },
  ];
  const rows = r?.rows ?? [];

  return (
    <section className="space-y-5">
      <PageHeader title="الذمم وأعمار الديون" breadcrumb={["المبيعات", "الذمم"]} icon={<Scale className="size-5" />}
        subtitle="أعمار الديون من تاريخ الاستحقاق: ما تأخر أكثر يظهر أولاً، مع استخدام الحد الائتماني وآخر سداد لكل عميل" />

      <div className="animate-in rounded-2xl bg-surface p-5 shadow-card ring-1 ring-line">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div>
            <p className="text-sm text-muted">إجمالي الذمم المستحقة</p>
            <p className="text-3xl font-black tabular-nums">{sum(total)} <span className="text-sm font-normal text-muted">ر.ي</span></p>
          </div>
          <div className="flex flex-wrap gap-6 text-sm">
            <div><p className="text-muted">متأخر السداد</p><p className="text-lg font-bold text-danger tabular-nums">{sum(r?.totals.overdue)}</p></div>
            <div><p className="text-muted">عملاء متأخرون</p><p className="text-lg font-bold tabular-nums">{r?.overdueCustomers ?? "…"} / {r?.customers ?? "…"}</p></div>
            <div><p className="text-muted">تجاوز الحدود</p><p className="text-lg font-bold text-warning tabular-nums">{sum(r?.overLimit)}</p></div>
          </div>
        </div>
        <div className="mt-4 flex h-4 overflow-hidden rounded-full bg-surface-alt">
          {agingBuckets.map((b) => <div key={b.key} className="transition-all" title={`${b.label}: ${sum(r?.totals[b.key])}`} style={{ width: `${total ? ((r?.totals[b.key] ?? 0) / total) * 100 : 0}%`, background: b.color }} />)}
        </div>
        <div className="mt-3 grid grid-cols-5 gap-2">
          {agingBuckets.map((b, i) => (
            <div key={b.key} style={stagger(i)} className="stagger rounded-lg bg-surface-alt px-3 py-2">
              <p className="flex items-center gap-1.5 text-[11px] text-muted"><i className="size-2 rounded-full" style={{ background: b.color }} />{b.key === "current" ? b.label : `${b.label} يوماً`}</p>
              <p className="font-bold tabular-nums">{sum(r?.totals[b.key])}</p>
              <p className="text-[10px] text-faint tabular-nums">{total ? pct(((r?.totals[b.key] ?? 0) / total) * 100) : "—"}</p>
            </div>
          ))}
        </div>
      </div>

      <DataTable columns={columns} rows={rows.slice((page - 1) * 20, page * 20)} rowKey={(x) => x.customerId} total={rows.length} page={page} pageSize={20} onPageChange={setPage}
        isLoading={report.isPending} error={report.error ? errorMessage(report.error) : null} onRowOpen={(x) => openStatement({ id: x.customerId, name: x.name })}
        emptyText="لا ذمم مستحقة." exportName="receivables-aging" quickSearch={false}
        filters={<>
          <Segmented aria-label="العملاء" value={onlyOverdue ? "overdue" : "all"} onChange={(v) => { setOnlyOverdue(v === "overdue"); setPage(1); }}
            options={[{ value: "all", label: "كل المدينين" }, { value: "overdue", label: "المتأخرون فقط" }]} />
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={setSearch} placeholder="عميل أو رمز…" onSubmit={() => { setSubmitted(search); setPage(1); }} /></div>
        </>} />
    </section>
  );
}

// ============================================================================
// المرتجعات
// ============================================================================

export function ReturnsScreen() {
  const queryClient = useQueryClient();
  const openInvoice = useOpenInvoice();
  const [status, setStatus] = useState("PendingApproval");
  const [rejecting, setRejecting] = useState<string | null>(null);
  const returns = useQuery({ queryKey: ["sales", "returns", status], queryFn: () => salesApi.returns(status), refetchInterval: status === "PendingApproval" ? 15_000 : false });
  const approve = useAction({
    run: (id: string) => salesApi.approveReturn(id),
    success: (r) => [decisionText(r, "اعتُمد المرتجع ورُحّل"), r.final ? "عاد السليم للسيارة وعُدّل رصيد العميل (أو صدر إشعار دائن)." : undefined],
    failure: "تعذر الاعتماد",
    invalidate: [["sales"], ["inventory"]],
  });

  return (
    <section className="space-y-5">
      <PageHeader title="المرتجعات" breadcrumb={["المبيعات", "المرتجعات"]} icon={<Undo2 className="size-5" />}
        subtitle="مرتبطة بالفاتورة الأصلية، تُعتمد من غير طالبها (BR-02)، وتُعكس ربحيتها بالتكلفة الأصلية (BR-15)" />
      <Tabs active={status} onChange={setStatus} tabs={(Object.keys(returnStatusInfo) as (keyof typeof returnStatusInfo)[]).map((k) => ({ key: k, label: returnStatusInfo[k].label }))} />
      {returns.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">{[0, 1].map((k) => <Skeleton key={k} className="h-56 !rounded-xl" />)}</div>}
      {returns.data?.length === 0 && <Card><EmptyState icon={<Undo2 className="size-6" />} title="لا مرتجعات" /></Card>}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {returns.data?.map((r, i) => (
          <article key={r.id} style={stagger(i)} className="stagger overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line">
            <div className="h-1" style={{ background: r.status === "PendingApproval" ? "var(--sr-warning)" : r.status === "Posted" ? "var(--sr-success)" : "var(--sr-danger)" }} />
            <div className="space-y-3 p-4">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <p className="font-bold">{r.customerName} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{r.number ?? ""}</span></p>
                  <p className="text-xs text-muted">على <button onClick={() => openInvoice({ id: r.invoiceId, number: r.invoiceNumber })} dir="ltr" className="font-mono text-primary hover:underline">{r.invoiceNumber}</button> · {r.repName} · {fmtDateTime(r.requestedAtUtc)}</p>
                </div>
                <Badge tone={returnStatusInfo[r.status].tone} dot>{returnStatusInfo[r.status].label}</Badge>
              </div>
              <p className="rounded-lg bg-surface-alt px-3 py-2 text-sm">«{r.reason}»</p>
              <ul className="divide-y divide-line rounded-xl ring-1 ring-line">
                {r.lines.map((l) => (
                  <li key={`${l.productId}-${l.condition}`} className="flex items-center gap-3 px-3 py-2 text-sm">
                    <span className="min-w-0 flex-1 truncate">{l.name}</span>
                    <Badge tone={l.condition === "Sound" ? "green" : "red"}>{l.condition === "Sound" ? "سليم ← السيارة" : "تالف ← معزول"}</Badge>
                    <span className="w-14 text-center tabular-nums">{qty(l.quantity)}</span>
                    <b className="w-24 text-end tabular-nums">{money(l.amount)}</b>
                  </li>
                ))}
              </ul>
              <div className="flex flex-wrap justify-between gap-2 text-xs text-muted">
                <span>القيمة <b className="text-fg tabular-nums">{money(r.total)}</b>{r.costAmount !== undefined && ` · التكلفة الأصلية ${money(r.costAmount)}`}</span>
                {r.status === "Posted" && <span>خُصم من الفاتورة {money(r.appliedToInvoice)}{r.creditNoteAmount > 0 && <> · <b className="text-info">إشعار دائن {money(r.creditNoteAmount)}</b></>}</span>}
              </div>
              {r.decisionNote && <p className="text-xs text-muted">{r.decidedByName}: «{r.decisionNote}»</p>}
              {r.canDecide && (
                <div className="flex gap-2">
                  <Button size="sm" variant="primary" className="flex-1" icon={<Check className="size-3.5" />} loading={approve.isPending && approve.variables === r.id} onClick={() => approve.mutate(r.id)}>اعتماد وترحيل</Button>
                  <Button size="sm" variant="danger" icon={<X className="size-3.5" />} onClick={() => setRejecting(r.id)}>رفض</Button>
                </div>
              )}
            </div>
          </article>
        ))}
      </div>
      <ReasonModal open={!!rejecting} title="رفض المرتجع" onClose={() => setRejecting(null)}
        onSubmit={(reason) => salesApi.rejectReturn(rejecting!, reason).then(() => { toast.success("رُفض المرتجع"); void queryClient.invalidateQueries({ queryKey: ["sales"] }); })} />
    </section>
  );
}

// ============================================================================
// اعتمادات المبيعات (طابور القرار للمشرف ومدير المبيعات)
// ============================================================================

export function SalesApprovalsScreen() {
  const queryClient = useQueryClient();
  const openInvoice = useOpenInvoice();
  const [rejecting, setRejecting] = useState<string | null>(null);
  const pending = useQuery({ queryKey: ["sales", "pending"], queryFn: salesApi.pendingInvoices, refetchInterval: 10_000 });
  const returns = useQuery({ queryKey: ["sales", "returns", "PendingApproval"], queryFn: () => salesApi.returns("PendingApproval"), refetchInterval: 15_000 });
  const approve = useAction({
    run: (id: string) => salesApi.approveInvoice(id),
    success: (r) => decisionText(r, "اعتُمدت الفاتورة ورُحّلت"),
    failure: "تعذر الاعتماد",
    invalidate: [["sales"]],
  });
  const list = pending.data ?? [];

  return (
    <section className="space-y-5">
      <PageHeader title="اعتمادات المبيعات" breadcrumb={["المبيعات", "الاعتمادات"]} icon={<ShieldAlert className="size-5" />}
        subtitle="فواتير أوقفها النظام لتجاوز الحد الائتماني أو صلاحية الخصم (BR-06). المندوب ينتظر عند العميل — قرارك يصله فوراً" />
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard label="فواتير بانتظار القرار" value={String(list.length)} icon={<Hourglass className="size-5" />} tone="warning" />
        <StatCard label="قيمتها" value={sum(list.reduce((s, x) => s + x.total, 0))} hint="ر.ي" icon={<CircleDollarSign className="size-5" />} />
        <StatCard label="تجاوز ائتماني" value={String(list.filter((x) => reasonsOf(x.reasons).credit).length)} icon={<Scale className="size-5" />} tone="danger" />
        <StatCard label="مرتجعات معلّقة" value={String(returns.data?.length ?? 0)} icon={<RotateCcw className="size-5" />} tone="info" />
      </div>
      {pending.isPending && <Skeleton className="h-48 !rounded-xl" />}
      {!pending.isPending && list.length === 0 && <Card><EmptyState icon={<Check className="size-6" />} title="لا شيء بانتظارك" description="كل الفواتير ضمن الحدود والصلاحيات." /></Card>}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
        {list.map((x, i) => {
          const reasons = reasonsOf(x.reasons);
          const after = x.openBalance + x.total;
          const max = Math.max(after, x.creditLimit, 1);
          return (
            <article key={x.id} style={stagger(i)} className="stagger overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-warning/40">
              <div className="flex items-start justify-between gap-3 border-b border-line p-4">
                <div>
                  <p className="font-bold">{x.customerName} <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{x.customerCode}</span></p>
                  <p className="text-xs text-muted">{x.repName} · {paymentInfo[x.paymentType].label} · {x.linesCount} صنف · {fmtRelative(x.createdAtUtc)}</p>
                </div>
                <div className="text-end"><p className="text-xl font-black tabular-nums">{money(x.total)}</p>{x.margin !== undefined && <p className="text-[11px] text-muted">هامش {money(x.margin)}</p>}</div>
              </div>
              <div className="space-y-3 p-4 text-sm">
                {reasons.credit && (
                  <div>
                    <p className="mb-1.5 flex items-center gap-1.5 font-semibold text-danger"><Scale className="size-4" />تتجاوز الحد بـ {money(after - x.creditLimit)} ر.ي</p>
                    <div className="relative h-3 overflow-hidden rounded-full bg-surface-alt">
                      <div className="absolute inset-y-0 start-0 bg-primary/70" style={{ width: `${(Math.max(0, x.openBalance) / max) * 100}%` }} />
                      <div className="absolute inset-y-0 bg-danger" style={{ insetInlineStart: `${(Math.max(0, x.openBalance) / max) * 100}%`, width: `${(x.total / max) * 100}%` }} />
                      <div className="absolute inset-y-0 w-0.5 bg-fg" style={{ insetInlineStart: `${(x.creditLimit / max) * 100}%` }} />
                    </div>
                    <p className="mt-1 text-[11px] text-muted">الذمة {money(x.openBalance)} + الفاتورة {money(x.total)} مقابل الحد {money(x.creditLimit)}</p>
                  </div>
                )}
                {reasons.discount && (
                  <p className="flex items-center gap-1.5 font-semibold text-warning"><TrendingDown className="size-4" />خصم يدوي {pct(x.maxManualDiscount)} وصلاحية المندوب {pct(x.repMaxDiscount)}</p>
                )}
                <div className="flex flex-wrap gap-2 pt-1">
                  <Button size="sm" variant="ghost" icon={<FileText className="size-3.5" />} onClick={() => openInvoice({ id: x.id, customerName: x.customerName })}>التفاصيل</Button>
                  {x.canDecide && <>
                    <Button size="sm" variant="primary" className="flex-1" icon={<Check className="size-3.5" />} loading={approve.isPending && approve.variables === x.id} onClick={() => approve.mutate(x.id)}>اعتماد وترحيل</Button>
                    <Button size="sm" variant="danger" icon={<X className="size-3.5" />} onClick={() => setRejecting(x.id)}>رفض</Button>
                  </>}
                </div>
              </div>
            </article>
          );
        })}
      </div>
      {(returns.data?.length ?? 0) > 0 && (
        <Card>
          <div className="flex items-center justify-between">
            <p className="flex items-center gap-2 font-bold"><Users className="size-4 text-info" />{returns.data!.length} مرتجع بانتظار الاعتماد</p>
            <p className="text-sm text-muted">بقيمة {money(returns.data!.reduce((s, r) => s + r.total, 0))} ر.ي — من شاشة «المرتجعات»</p>
          </div>
        </Card>
      )}
      <ReasonModal open={!!rejecting} title="رفض الفاتورة" onClose={() => setRejecting(null)}
        onSubmit={(reason) => salesApi.rejectInvoice(rejecting!, reason).then(() => { toast.success("رُفضت الفاتورة"); void queryClient.invalidateQueries({ queryKey: ["sales"] }); })} />
    </section>
  );
}

// ============================================================================
// حساب العميل داخل ملف العميل 360: الذمة وأعمارها وفواتيره المفتوحة واختصارات الكشف والتحصيل
// ============================================================================

export function CustomerAccountTab({ customerId, customerName }: { customerId: string; customerName: string }) {
  const { user } = useAuth();
  const openStatement = useOpenStatement();
  const openInvoice = useOpenInvoice();
  const collect = useCollect();
  const statement = useQuery({ queryKey: ["sales", "statement", customerId, "360"], queryFn: () => salesApi.statement(customerId) });
  const open = useQuery({ queryKey: ["sales", "open-invoices", customerId], queryFn: () => salesApi.openInvoices(customerId) });
  const s = statement.data;
  if (statement.isPending) return <Skeleton className="h-64 !rounded-xl" />;
  if (!s) return null;
  const utilization = s.creditLimit > 0 ? (s.aging.total / s.creditLimit) * 100 : 0;

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        <StatCard label="الذمة الحالية" value={sum(s.aging.total)} hint={`من حد ${sum(s.creditLimit)}`} icon={<Scale className="size-5" />} />
        <StatCard label="متأخر السداد" value={sum(s.aging.overdue)} hint="ر.ي" icon={<AlarmClock className="size-5" />} tone={s.aging.overdue > 0 ? "danger" : "success"} />
        <StatCard label="استخدام الحد" value={pct(utilization)} hint={s.paymentTermDays ? `أجل ${s.paymentTermDays} يوماً` : "عميل نقدي"} icon={<CircleDollarSign className="size-5" />} tone={utilization > 90 ? "warning" : "primary"} />
        <StatCard label="حركة 90 يوماً" value={sum(s.totalDebit)} hint={`سُدد ${sum(s.totalCredit)}`} icon={<ReceiptText className="size-5" />} tone="info" />
      </div>
      <div className="flex flex-wrap gap-2">
        <Button icon={<FileText className="size-4" />} onClick={() => openStatement({ id: customerId, name: customerName })}>كشف الحساب الكامل</Button>
        {can(user, Permissions.sales.collectionCreate) && s.aging.total > 0 && <Button variant="primary" icon={<ReceiptText className="size-4" />} onClick={() => collect({ customerId, customerName })}>تحصيل</Button>}
      </div>
      <Card padded={false}>
        <h3 className="border-b border-line px-4 py-3 font-bold">الفواتير المفتوحة</h3>
        <ul className="divide-y divide-line">
          {(open.data?.invoices ?? []).map((i) => (
            <li key={i.id}>
              <button onClick={() => openInvoice({ id: i.id, number: i.number })} className="flex w-full items-center gap-3 px-4 py-2.5 text-start hover:bg-surface-alt">
                <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-semibold">{i.number}</span>
                <span className="text-xs text-muted">{fmtDate(i.invoiceDate)}</span>
                <span className="flex-1">{i.daysOverdue > 0 ? <Badge tone={i.daysOverdue > 60 ? "red" : "amber"}>متأخرة {i.daysOverdue} يوماً</Badge> : <span className="text-xs text-muted">تستحق {fmtDate(i.dueDate)}</span>}</span>
                <b className="tabular-nums">{money(i.balance)}</b>
              </button>
            </li>
          ))}
          {open.data?.invoices.length === 0 && <li className="p-6 text-center text-sm text-faint">لا فواتير مفتوحة — العميل مسدد بالكامل</li>}
        </ul>
      </Card>
    </div>
  );
}
