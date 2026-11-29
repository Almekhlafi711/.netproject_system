import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeftRight, CheckSquare, History, Square, UserX, Users } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, SearchInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { CountUp, Skeleton, stagger } from "../../components/ui/motion";
import { initials } from "../messages/messages-api";
import { money } from "../catalog/catalog-api";
import { formatDateTime } from "../archive/archive-api";
import { useOpenCustomer } from "./customers-screen";
import { TransferModal } from "./transfer-modal";
import { customersApi, debtLabels, segmentOf, type AssignmentLogItem } from "./customers-api";

const UNASSIGNED = "__unassigned";

/**
 * الإسناد والتحويل (FR-07): لوحة محافظ المناديب.
 * اختر مندوباً (أو «بلا مندوب») ← حدّد عملاء ← انقلهم دفعة واحدة لمندوب آخر.
 * التبويب الثاني سجل كل التحويلات بقراراتها وأسبابها.
 */
export function AssignmentsScreen() {
  const { user } = useAuth();
  const openCustomer = useOpenCustomer();
  const canAssign = can(user, Permissions.customers.assign);
  const [tab, setTab] = useState<"board" | "log">("board");
  const [source, setSource] = useState<string>("");
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [transferring, setTransferring] = useState(false);
  const [logPage, setLogPage] = useState(1);
  const [logSearch, setLogSearch] = useState("");
  const [logSubmitted, setLogSubmitted] = useState("");

  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps });
  const stats = useQuery({ queryKey: ["crm", "stats"], queryFn: customersApi.stats });
  const customers = useQuery({
    queryKey: ["crm", "customers", "board", source],
    queryFn: () => customersApi.list({ page: 1, pageSize: 200, ...(source === UNASSIGNED ? { unassigned: true } : { repId: source }) }),
    enabled: !!source,
  });
  const log = useQuery({
    queryKey: ["crm", "assignments", "log", logPage, logSubmitted],
    queryFn: () => customersApi.log({ page: logPage, search: logSubmitted }),
    enabled: tab === "log",
    placeholderData: (p) => p,
  });

  const max = useMemo(() => Math.max(1, ...(reps.data ?? []).map((r) => r.customers)), [reps.data]);
  const items = customers.data?.items ?? [];
  const allSelected = items.length > 0 && items.every((c) => selected.has(c.id));
  const sourceName = source === UNASSIGNED ? "العملاء بلا مندوب" : reps.data?.find((r) => r.repId === source)?.name;

  const pick = (id: string) => {
    setSource(id);
    setSelected(new Set());
  };
  const toggle = (id: string) => setSelected((s) => {
    const next = new Set(s);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    return next;
  });

  const logColumns: Column<AssignmentLogItem>[] = [
    { key: "at", header: "التاريخ", value: (r) => r.assignedAtUtc, render: (r) => <span className="text-sm text-muted">{formatDateTime(r.assignedAtUtc)}</span> },
    { key: "customer", header: "العميل", value: (r) => r.customerName, render: (r) => <span><b>{r.customerName}</b> <span dir="ltr" className="whitespace-nowrap font-mono text-xs text-faint">{r.customerCode}</span></span> },
    {
      key: "move", header: "الانتقال", value: (r) => `${r.previousRepName ?? ""} ← ${r.repName}`,
      render: (r) => (
        <span className="flex items-center gap-2 text-sm">
          {r.previousRepName ? <span className="text-muted line-through decoration-faint">{r.previousRepName}</span> : <Badge tone="slate">أول إسناد</Badge>}
          <ArrowLeftRight className="size-3.5 text-faint" />
          <b>{r.repName}</b>
        </span>
      ),
    },
    { key: "debt", header: "مسؤولية الدين", value: (r) => (r.debtResponsibility ? debtLabels[r.debtResponsibility] : ""), hidden: true, render: (r) => <span className="text-xs text-muted">{r.debtResponsibility ? debtLabels[r.debtResponsibility] : "—"}</span> },
    { key: "reason", header: "السبب", value: (r) => r.reason ?? "", render: (r) => <span className="text-sm">{r.reason ?? "—"}</span> },
    { key: "by", header: "بواسطة", value: (r) => r.assignedByName, mobile: false, render: (r) => <span className="text-sm text-muted">{r.assignedByName}</span> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الإسناد والتحويل" breadcrumb={["العملاء", "الإسناد والتحويل"]} icon={<ArrowLeftRight className="size-5" />}
        subtitle="العميل لا يُسند إلا لمندوب واحد في الفترة الواحدة، والفترات السابقة لا تُحذف (BR-04)" />

      <Tabs active={tab} onChange={setTab} tabs={[
        { key: "board", label: "محافظ المناديب", icon: <Users className="size-4" /> },
        { key: "log", label: "سجل التحويلات", icon: <History className="size-4" /> },
      ]} />

      {tab === "board" ? (
        <div className="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(300px,380px)_1fr]">
          {/* ===== المحافظ ===== */}
          <div className="space-y-2">
            {reps.isPending && [0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-20 !rounded-xl" />)}
            {(stats.data?.unassigned ?? 0) > 0 && (
              <button onClick={() => pick(UNASSIGNED)}
                className={`stagger flex w-full items-center gap-3 rounded-xl p-3 text-start ring-1 transition ${source === UNASSIGNED ? "bg-warning-soft ring-2 ring-warning" : "bg-surface ring-line hover:bg-surface-alt"}`}>
                <span className="grid size-11 place-items-center rounded-full bg-warning-soft text-warning"><UserX className="size-5" /></span>
                <span className="flex-1"><b className="block text-sm">بلا مندوب</b><span className="text-xs text-muted">بحاجة لإسناد</span></span>
                <span className="text-xl font-bold text-warning"><CountUp value={stats.data!.unassigned} /></span>
              </button>
            )}
            {reps.data?.map((r, k) => (
              <button key={r.repId} onClick={() => pick(r.repId)} style={stagger(k + 1)}
                className={`stagger lift flex w-full items-center gap-3 rounded-xl p-3 text-start ring-1 ${source === r.repId ? "bg-primary-soft ring-2 ring-primary" : "bg-surface ring-line"}`}>
                <span className={`grid size-11 shrink-0 place-items-center rounded-full text-sm font-bold ${source === r.repId ? "bg-primary text-primary-fg" : "bg-primary-soft text-primary"}`}>{initials(r.name)}</span>
                <span className="min-w-0 flex-1">
                  <span className="flex items-center justify-between gap-2">
                    <b className="truncate text-sm">{r.name}</b>
                    <span className="text-lg font-bold tabular-nums"><CountUp value={r.customers} /></span>
                  </span>
                  {/* شريط حجم المحفظة نسبةً لأكبر محفظة: يكشف عدم التوازن بين المناديب بنظرة */}
                  <span className="mt-1.5 block h-1.5 overflow-hidden rounded-full bg-surface-alt">
                    <span className="block h-full rounded-full bg-primary transition-[width] duration-700" style={{ width: `${(r.customers / max) * 100}%` }} />
                  </span>
                  <span className="mt-1 block text-[11px] text-muted">حدود ائتمانية {money(r.totalCreditLimit)} ر.ي</span>
                </span>
              </button>
            ))}
          </div>

          {/* ===== عملاء المحفظة المختارة ===== */}
          <Card padded={false} className="min-h-80">
            {!source ? (
              <EmptyState icon={<Users className="size-6" />} title="اختر مندوباً لعرض عملائه" description="ثم حدد العملاء وانقلهم لمندوب آخر دفعة واحدة." />
            ) : (
              <>
                <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line px-4 py-3">
                  <div className="flex items-center gap-3">
                    <button onClick={() => setSelected(allSelected ? new Set() : new Set(items.map((c) => c.id)))} className="text-muted hover:text-primary" aria-label="تحديد الكل">
                      {allSelected ? <CheckSquare className="size-5 text-primary" /> : <Square className="size-5" />}
                    </button>
                    <div>
                      <p className="font-bold">{sourceName}</p>
                      <p className="text-xs text-muted">{items.length} عميل · المحدد {selected.size}</p>
                    </div>
                  </div>
                  {canAssign && (
                    <Button variant="primary" icon={<ArrowLeftRight className="size-4" />} disabled={selected.size === 0} onClick={() => setTransferring(true)}>
                      {source === UNASSIGNED ? "إسناد المحدد" : "نقل المحدد إلى…"}
                    </Button>
                  )}
                </div>
                <ul className="max-h-[560px] divide-y divide-line overflow-auto">
                  {customers.isPending && <li className="p-4"><Skeleton className="h-10" /></li>}
                  {customers.error && <li className="p-4 text-sm text-danger">{errorMessage(customers.error)}</li>}
                  {items.map((c, k) => {
                    const seg = segmentOf(c.segment);
                    const isSelected = selected.has(c.id);
                    return (
                      <li key={c.id} className={`stagger flex items-center gap-3 px-4 py-2.5 transition-colors ${isSelected ? "bg-primary-soft/60" : "hover:bg-surface-alt"}`} style={stagger(Math.min(k, 12))}>
                        <input type="checkbox" checked={isSelected} onChange={() => toggle(c.id)} className="size-4 accent-[var(--sr-primary)]" aria-label={`تحديد ${c.name}`} />
                        <span className="size-2.5 rounded-full" style={{ background: seg.color }} title={seg.label} />
                        <button onClick={() => openCustomer(c)} className="min-w-0 flex-1 text-start">
                          <span className="block truncate text-sm font-semibold hover:text-primary">{c.name}</span>
                          <span className="block text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{c.code}</span> · {c.territoryName ?? "—"}</span>
                        </button>
                        {c.status === "Suspended" && <Badge tone="red">موقوف</Badge>}
                        <span className="font-mono text-xs tabular-nums text-muted">{money(c.creditLimit)}</span>
                      </li>
                    );
                  })}
                </ul>
              </>
            )}
          </Card>
        </div>
      ) : (
        <div className="space-y-3">
          <DataTable columns={logColumns} rows={log.data?.items} rowKey={(r) => `${r.customerId}-${r.assignedAtUtc}`} total={log.data?.totalCount}
            page={logPage} pageSize={20} onPageChange={setLogPage} isLoading={log.isPending} onRowOpen={(r) => openCustomer({ id: r.customerId, name: r.customerName })}
            emptyText="لا تحويلات بعد." exportName="customer-transfers" quickSearch={false}
            filters={<div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={logSearch} onChange={setLogSearch} placeholder="العميل أو المندوب…" onSubmit={() => { setLogSubmitted(logSearch); setLogPage(1); }} /></div>} />
        </div>
      )}

      <TransferModal open={transferring} onClose={() => setTransferring(false)} customerIds={[...selected]}
        currentRepId={source === UNASSIGNED ? null : source} onDone={() => setSelected(new Set())}
        title={source === UNASSIGNED ? `إسناد ${selected.size} عميل` : `نقل ${selected.size} عميل من ${sourceName}`} />
    </section>
  );
}
