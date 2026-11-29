import { useQuery } from "@tanstack/react-query";
import { FileMinus2, Receipt, Scale, Undo2 } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { fmtDate, fmtMoney } from "../../lib/format";
import { useListState } from "../../lib/use-list-state";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge } from "../../components/ui/fields";
import { ListSearch } from "../../components/ui/list-tools";
import { PageHeader } from "../../components/ui/page-header";
import { Segmented } from "../../components/ui/segmented";
import { PeriodPicker, usePeriod } from "../profitability/profit-common";
import { useOpenInvoice } from "./sales-nav";
import type { CreditNoteRow } from "./sales-api";

// ============================================================================
// الإشعارات الدائنة (UC-13، FR-12): كل تصحيح مالي بعد الترحيل مستند رسمي مرقّم بسببه ومُصدره — المستقلة (خطأ سعر، خصم لم يُطبَّق،
// تسوية) والناتجة عن مرتجع زاد عن رصيد فاتورته. ما خُصم من رصيد الفاتورة، وما بقي رصيداً دائناً للعميل.
// ============================================================================

interface CreditNoteList { items: CreditNoteRow[]; totalCount: number; periodCount: number; total: number; adjustments: number; fromReturns: number }

const sources = [{ value: "", label: "الكل" }, { value: "Adjustment", label: "تصحيحات مالية" }, { value: "Return", label: "من مرتجعات" }] as const;

export function CreditNotesScreen() {
  const period = usePeriod(90);
  const list = useListState({ source: "" }, 25);
  const { page, filters: f, query } = list;
  const openInvoice = useOpenInvoice();
  const q = new URLSearchParams({ from: period.from, to: period.to, page: String(page), pageSize: String(list.pageSize), ...(query ? { search: query } : {}), ...(f.source ? { source: f.source } : {}) });
  const result = useQuery({ queryKey: ["sales", "credit-notes", period.from, period.to, query, f.source, page], queryFn: () => api.get<CreditNoteList>(`/api/v1/sales/credit-notes?${q}`), placeholderData: (p) => p });
  const d = result.data;

  // النوع تحت الرقم، وتوزيع المبلغ (من رصيد الفاتورة / رصيد دائن للعميل) تحته حين يكون فيه رصيد دائن
  const columns: Column<CreditNoteRow>[] = [
    {
      key: "number", header: "الإشعار", value: (r) => r.number,
      render: (r) => (
        <div className="space-y-0.5">
          <p dir="ltr" className="whitespace-nowrap text-end font-mono text-xs font-semibold">{r.number}</p>
          <Badge tone={r.source === "Return" ? "slate" : "red"}>{r.source === "Return" ? "من مرتجع" : "تصحيح مالي"}</Badge>
        </div>
      ),
    },
    { key: "date", header: "التاريخ", value: (r) => r.date, render: (r) => <span className="whitespace-nowrap text-muted">{fmtDate(r.date)}</span> },
    { key: "customer", header: "العميل", value: (r) => r.customerName, render: (r) => <b>{r.customerName}</b> },
    { key: "invoice", header: "الفاتورة", value: (r) => r.invoiceNumber, render: (r) => <span dir="ltr" className="whitespace-nowrap font-mono text-xs">{r.invoiceNumber}</span> },
    {
      key: "amount", header: "المبلغ", value: (r) => r.amount,
      render: (r) => (
        <span className="tabular-nums">
          <b>{fmtMoney(r.amount)}</b>
          {r.customerCredit > 0 && <span className="block text-[11px] text-info">منه رصيد دائن {fmtMoney(r.customerCredit)}</span>}
        </span>
      ),
    },
    { key: "reason", header: "السبب", value: (r) => r.reason, mobile: false, render: (r) => <span className="line-clamp-2 max-w-xs text-xs text-muted" title={r.reason}>{r.reason}</span> },
    { key: "applied", header: "من رصيد الفاتورة", value: (r) => r.appliedToInvoice, hidden: true, render: (r) => <span className="tabular-nums">{fmtMoney(r.appliedToInvoice)}</span> },
    { key: "credit", header: "رصيد دائن للعميل", value: (r) => r.customerCredit, hidden: true, render: (r) => <span className="tabular-nums">{fmtMoney(r.customerCredit)}</span> },
    { key: "by", header: "المُصدر", value: (r) => r.issuedByName ?? "", hidden: true, render: (r) => r.issuedByName ?? "—" },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الإشعارات الدائنة" breadcrumb={["المبيعات والتحصيل", "الإشعارات الدائنة"]} icon={<FileMinus2 className="size-5" />}
        subtitle="الفاتورة المرحّلة لا تُعدَّل: كل تصحيح بعدها مستند رسمي بسببه، يُخفّض صافي مبيعاتها في الربحية ويُصدَّر إلى ERP"
        actions={<PeriodPicker period={period} />} />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard label="الإشعارات في الفترة" value={d?.periodCount ?? 0} tone="primary" icon={<Receipt className="size-5" />} />
        <StatCard label="إجمالي قيمتها" value={fmtMoney(d?.total ?? 0)} tone="info" icon={<Scale className="size-5" />} />
        <StatCard label="تصحيحات مالية" value={fmtMoney(d?.adjustments ?? 0)} tone="danger" icon={<FileMinus2 className="size-5" />} hint="خطأ سعر، خصم لم يُطبَّق، تسوية" />
        <StatCard label="ناتجة عن مرتجعات" value={fmtMoney(d?.fromReturns ?? 0)} tone="warning" icon={<Undo2 className="size-5" />} hint="مرتجع زاد عن رصيد فاتورته" />
      </div>

      <DataTable columns={columns} rows={d?.items} rowKey={(r) => r.id} total={d?.totalCount} page={page} pageSize={list.pageSize} onPageChange={list.setPage}
        isLoading={result.isPending} error={result.error ? errorMessage(result.error) : null} exportName="credit-notes" emptyText="لا إشعارات دائنة في الفترة."
        onRowOpen={(r) => openInvoice({ id: r.invoiceId, number: r.invoiceNumber })} quickSearch={false}
        filters={<>
          <Segmented options={sources} value={f.source} onChange={(v) => list.set("source", v)} aria-label="نوع الإشعار" />
          <ListSearch list={list} placeholder="رقم الإشعار أو الفاتورة أو العميل…" />
        </>} />
    </section>
  );
}
