import { useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, ArrowDownLeft, ArrowUpRight, Boxes, ClipboardCheck, Grid3x3, History, PackageOpen, Plus, Truck, Warehouse } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth, useCanSeeCost } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Field, SearchInput, SelectInput, TextInput, StatusBadge } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { CountUp, Skeleton, stagger } from "../../components/ui/motion";
import { useWorkspace } from "../../workspace/workspace";
import { formatDateTime } from "../archive/archive-api";
import { money } from "../catalog/catalog-api";
import { customersApi } from "../customers/customers-api";
import { inventoryApi, movementInfo, qty, type LocationSummary, type MovementRow, type MovementType } from "./inventory-api";

/**
 * لوحة المخزون: قيمة المخزون موزعة بين المستودع والسيارات، وما في الطريق، والمعلّق للاعتماد،
 * وبطاقة لكل موقع، والأصناف الحرجة — كما في لوحات أنظمة إدارة المخزون العالمية. القيمة بالتكلفة لمن يملك
 * catalog.cost.read وحده (F3.13)؛ أمين المستودع يرى المخزون نفسه بالوحدات.
 */
export function InventoryOverviewScreen() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const [adding, setAdding] = useState(false);
  const overview = useQuery({ queryKey: ["inventory", "overview"], queryFn: inventoryApi.overview, refetchInterval: 60_000 });
  const o = overview.data;
  const go = (screen: string, title: string) => open({ key: screen, screen, title });
  const seeCost = useCanSeeCost();
  const measure = (l: LocationSummary) => (seeCost ? l.value ?? 0 : l.units);
  const show = (n: number | undefined) => (seeCost ? money(n) : qty(n ?? 0));
  const locations = o?.locations ?? [];
  const maxValue = Math.max(1, ...locations.map(measure));
  const inWarehouses = seeCost ? o?.warehouseValue ?? 0 : locations.filter((l) => l.kind === "Warehouse").reduce((n, l) => n + l.units, 0);
  const inVans = seeCost ? o?.vanValue ?? 0 : locations.filter((l) => l.kind === "Van").reduce((n, l) => n + l.units, 0);
  const total = seeCost ? o?.totalValue ?? 0 : inWarehouses + inVans;
  const warehousePct = total ? Math.round((inWarehouses / total) * 100) : 0;

  if (overview.isPending) return <div className="space-y-4"><Skeleton className="h-36 !rounded-2xl" /><Skeleton className="h-72 !rounded-xl" /></div>;

  return (
    <section className="space-y-5">
      <PageHeader title="لوحة المخزون" breadcrumb={["المخزون", "اللوحة"]} icon={<Boxes className="size-5" />} subtitle="الرصيد ناتج الحركات دائماً، ولا يُعدَّل يدوياً (BR-09)"
        actions={can(user, Permissions.inventory.transferExecute) && <Button icon={<Plus className="size-4" />} onClick={() => setAdding(true)}>موقع مخزني</Button>} />

      {/* قيمة المخزون وتوزيعها */}
      <div className="hero-panel animate-in rounded-2xl bg-gradient-to-l from-header to-header-2 p-6 text-white shadow-pop">
        <div className="flex flex-wrap items-end justify-between gap-6">
          <div>
            <p className="text-sm text-white/60">{seeCost ? "قيمة المخزون بالتكلفة" : "الوحدات في المخزون"}</p>
            <p className="mt-1 text-4xl font-black tabular-nums"><CountUp value={Math.round(total)} /> <span className="text-base font-semibold text-white/60">{seeCost ? "ر.ي" : "وحدة"}</span></p>
          </div>
          <div className="min-w-72 flex-1 space-y-2">
            <div className="flex h-3 overflow-hidden rounded-full bg-white/10">
              <span className="bg-accent transition-[width] duration-1000" style={{ width: `${warehousePct}%` }} />
              <span className="bg-[var(--sr-section-field)] transition-[width] duration-1000" style={{ width: `${100 - warehousePct}%` }} />
            </div>
            <div className="flex justify-between text-xs text-white/70">
              <span className="flex items-center gap-1.5"><span className="size-2 rounded-full bg-accent" />المستودعات {show(inWarehouses)} ({warehousePct}%)</span>
              <span className="flex items-center gap-1.5"><span className="size-2 rounded-full bg-[var(--sr-section-field)]" />السيارات {show(inVans)} ({100 - warehousePct}%)</span>
            </div>
          </div>
        </div>
      </div>

      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="في الطريق" value={o?.inTransit ?? 0} hint={seeCost ? `بقيمة ${money(o?.inTransitValue)} — خرجت ولم تُستلم` : "خرجت ولم تُستلم"} icon={<Truck className="size-5" />} tone="warning" onClick={() => go("inventory.transfers", "التحويلات")} />
        <StatCard className="stagger" style={stagger(1)} label="طلبات بانتظار التحميل" value={o?.pendingRequests ?? 0} icon={<PackageOpen className="size-5" />} tone="info" onClick={() => go("inventory.requests", "طلبات المخزون")} />
        <StatCard className="stagger" style={stagger(2)} label="جرد وفروق بانتظار الاعتماد" value={(o?.pendingCounts ?? 0) + (o?.pendingVariances ?? 0)} icon={<ClipboardCheck className="size-5" />} tone="danger" onClick={() => go("inventory.counts", "الجرد")} />
        <StatCard className="stagger" style={stagger(3)} label="حركات اليوم" value={o?.movementsToday ?? 0} icon={<History className="size-5" />} onClick={() => go("inventory.movements", "دفتر الحركات")} />
      </div>

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-3">
        <Card className="xl:col-span-2" padded={false}>
          <p className="border-b border-line px-5 py-3 font-bold">المواقع المخزنية</p>
          <div className="grid grid-cols-1 gap-3 p-4 sm:grid-cols-2">
            {locations.map((l, i) => <LocationCard key={l.id} l={l} measure={measure(l)} max={maxValue} index={i} seeCost={seeCost} />)}
          </div>
        </Card>
        <Card padded={false}>
          <p className="flex items-center gap-2 border-b border-line px-5 py-3 font-bold"><AlertTriangle className="size-4 text-warning" />أصناف حرجة</p>
          <ul className="divide-y divide-line">
            {o?.lowStock.length === 0 && <li className="p-6 text-center text-sm text-faint">لا أصناف حرجة 👌</li>}
            {o?.lowStock.map((x, i) => (
              <li key={`${x.locationId}-${x.productName}`} style={stagger(i)} className="stagger flex items-center gap-3 px-4 py-2.5">
                <span className="min-w-0 flex-1"><b className="block truncate text-sm">{x.productName}</b><span className="text-xs text-muted">{x.locationName}</span></span>
                <span className={`rounded-full px-2 py-0.5 text-xs font-bold ${x.quantity < 5 ? "bg-danger-soft text-danger" : "bg-warning-soft text-warning"}`}>{qty(x.quantity)}</span>
              </li>
            ))}
          </ul>
        </Card>
      </div>

      <LocationModal open={adding} onClose={() => setAdding(false)} />
    </section>
  );
}

function LocationCard({ l, measure, max, index, seeCost }: { l: LocationSummary; measure: number; max: number; index: number; seeCost: boolean }) {
  const van = l.kind === "Van";
  return (
    <div style={stagger(index)} className="stagger lift rounded-xl p-4 ring-1 ring-line">
      <div className="flex items-start gap-3">
        <span className={`grid size-11 place-items-center rounded-xl ${van ? "bg-[var(--sr-section-field)]/10 text-[var(--sr-section-field)]" : "bg-warning-soft text-warning"}`}>
          {van ? <Truck className="size-5" /> : <Warehouse className="size-5" />}
        </span>
        <div className="min-w-0 flex-1">
          <p className="truncate font-bold">{l.name}</p>
          <p className="text-xs text-muted"><span dir="ltr" className="whitespace-nowrap font-mono">{l.code}</span>{l.plateNumber && ` · لوحة ${l.plateNumber}`}</p>
        </div>
      </div>
      <div className="mt-3 flex items-end justify-between">
        <div>
          <p className="text-[11px] text-muted">{seeCost ? "القيمة" : "الوحدات"}</p>
          <p className="text-lg font-bold tabular-nums">{seeCost ? money(l.value) : qty(l.units)}</p>
        </div>
        <div className="text-end text-xs text-muted"><p>{l.skus} صنف</p>{seeCost && <p>{qty(l.units)} وحدة</p>}</div>
      </div>
      <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-surface-alt">
        <span className={`block h-full rounded-full transition-[width] duration-700 ${van ? "bg-[var(--sr-section-field)]" : "bg-accent"}`} style={{ width: `${(measure / max) * 100}%` }} />
      </div>
    </div>
  );
}

function LocationModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [form, setForm] = useState({ kind: "Van" as "Van" | "Warehouse", code: "", name: "", repId: "", plateNumber: "" });
  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: open });
  const save = useAction({
    run: () => inventoryApi.createLocation({ ...form, repId: form.kind === "Van" ? form.repId : null }),
    success: "أُضيف الموقع",
    failure: "تعذر الحفظ",
    invalidate: [["inventory"]],
    onSuccess: () => { onClose(); },
  });
  return (
    <FormModal open={open} onClose={onClose} title="موقع مخزني جديد" submitLabel="حفظ"
      submitting={save.isPending} canSubmit={!(!form.code || !form.name || (form.kind === "Van" && !form.repId))} onSubmit={() => save.mutate()}>
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field label="النوع"><SelectInput value={form.kind} onChange={(e) => setForm((f) => ({ ...f, kind: e.target.value as "Van" | "Warehouse" }))} options={[{ value: "Van", label: "سيارة مندوب" }, { value: "Warehouse", label: "مستودع" }]} /></Field>
        <Field label="الرمز"><TextInput dir="ltr" value={form.code} onChange={(e) => setForm((f) => ({ ...f, code: e.target.value.toUpperCase() }))} placeholder="VAN-05" /></Field>
        <Field label="الاسم"><TextInput value={form.name} onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))} /></Field>
        {form.kind === "Van" && <>
          <Field label="المندوب"><SelectInput value={form.repId} onChange={(e) => setForm((f) => ({ ...f, repId: e.target.value }))} placeholder="اختر" options={(reps.data ?? []).map((r) => ({ value: r.repId, label: r.name }))} /></Field>
          <Field label="رقم اللوحة"><TextInput dir="ltr" value={form.plateNumber} onChange={(e) => setForm((f) => ({ ...f, plateNumber: e.target.value }))} /></Field>
        </>}
      </div>
    </FormModal>
  );
}

/**
 * مصفوفة الأرصدة: الأصناف صفوفاً والمواقع أعمدة (كما في تقارير ERP)، والخلية ملونة بكثافة الكمية.
 * التبديل بين الكمية والقيمة (لمن يملك catalog.cost.read وحده، F3.13)، ومجاميع لكل صف وعمود.
 */
export function StockMatrixScreen() {
  const balances = useQuery({ queryKey: ["inventory", "balances"], queryFn: () => inventoryApi.balances() });
  const seeCost = useCanSeeCost();
  const [measure, setMeasure] = useState<"quantity" | "value">("quantity");
  const [search, setSearch] = useState("");

  const { locations, rows, max, totals } = useMemo(() => {
    const data = balances.data ?? [];
    const locs = [...new Map(data.map((b) => [b.locationId, { id: b.locationId, name: b.locationName, kind: b.locationKind }])).values()]
      .sort((a, b) => (a.kind === b.kind ? a.name.localeCompare(b.name, "ar") : a.kind === "Warehouse" ? -1 : 1));
    const byProduct = new Map<string, { id: string; name: string; code: string; category: string; cells: Record<string, number> }>();
    for (const b of data) {
      const row = byProduct.get(b.productId) ?? { id: b.productId, name: b.productName, code: b.productCode, category: b.category, cells: {} };
      row.cells[b.locationId] = measure === "quantity" ? b.quantity : b.value ?? 0;
      byProduct.set(b.productId, row);
    }
    const term = search.trim();
    const list = [...byProduct.values()].filter((r) => !term || r.name.includes(term) || r.code.includes(term.toUpperCase()))
      .sort((a, b) => a.category.localeCompare(b.category, "ar") || a.name.localeCompare(b.name, "ar"));
    const values = list.flatMap((r) => Object.values(r.cells));
    const colTotals = Object.fromEntries(locs.map((l) => [l.id, list.reduce((s, r) => s + (r.cells[l.id] ?? 0), 0)]));
    return { locations: locs, rows: list, max: Math.max(1, ...values), totals: colTotals };
  }, [balances.data, measure, search]);

  const fmt = (n: number) => (measure === "value" ? money(n) : qty(n));

  return (
    <section className="space-y-5">
      <PageHeader title="مصفوفة الأرصدة" breadcrumb={["المخزون", "الأرصدة"]} icon={<Grid3x3 className="size-5" />} subtitle="كل صنف في كل موقع — الخلية الأغمق كمية أكبر" />
      <div className="flex flex-wrap items-center gap-3">
        {seeCost && (
          <div role="radiogroup" className="flex rounded-lg bg-surface p-1 ring-1 ring-line">
            {([["quantity", "الكمية"], ["value", "القيمة"]] as const).map(([k, label]) => (
              <button key={k} role="radio" aria-checked={measure === k} onClick={() => setMeasure(k)}
                className={`rounded-md px-4 py-1.5 text-sm font-semibold transition ${measure === k ? "bg-primary text-primary-fg" : "text-muted"}`}>{label}</button>
            ))}
          </div>
        )}
        <div className="w-72"><SearchInput value={search} onChange={setSearch} placeholder="تصفية الأصناف" /></div>
      </div>
      {balances.isPending ? <Skeleton className="h-96 !rounded-xl" /> : (
        <div className="overflow-auto rounded-xl bg-surface shadow-card ring-1 ring-line">
          <table className="w-full border-separate border-spacing-0 text-sm">
            <thead className="sticky top-0 z-[1] bg-surface-alt text-xs">
              <tr>
                <th className="sticky start-0 z-[2] min-w-56 border-b border-line bg-surface-alt px-4 py-3 text-start font-bold">الصنف</th>
                {locations.map((l) => (
                  <th key={l.id} className="min-w-28 border-b border-line px-3 py-3 text-center font-medium">
                    <span className="flex flex-col items-center gap-1">{l.kind === "Van" ? <Truck className="size-4 text-[var(--sr-section-field)]" /> : <Warehouse className="size-4 text-warning" />}{l.name.replace("سيارة ", "")}</span>
                  </th>
                ))}
                <th className="min-w-28 border-b border-line bg-primary-soft px-3 py-3 text-center font-bold">الإجمالي</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => {
                const total = Object.values(r.cells).reduce((a, b) => a + b, 0);
                return (
                  <tr key={r.id} className="hover:bg-surface-alt/60">
                    <td className="sticky start-0 border-b border-line bg-surface px-4 py-2"><b className="block">{r.name}</b><span className="text-[11px] text-faint">{r.category}</span></td>
                    {locations.map((l) => {
                      const v = r.cells[l.id] ?? 0;
                      const intensity = v > 0 ? 0.08 + (v / max) * 0.5 : 0;
                      return (
                        <td key={l.id} className="border-b border-line px-3 py-2 text-center font-mono tabular-nums"
                          style={{ background: v > 0 ? `color-mix(in srgb, var(--sr-primary) ${Math.round(intensity * 100)}%, transparent)` : undefined }}>
                          {v ? fmt(v) : <span className="text-faint">·</span>}
                        </td>
                      );
                    })}
                    <td className="border-b border-line bg-primary-soft/50 px-3 py-2 text-center font-mono font-bold tabular-nums">{fmt(total)}</td>
                  </tr>
                );
              })}
            </tbody>
            <tfoot className="sticky bottom-0 bg-surface-alt font-bold">
              <tr>
                <td className="sticky start-0 bg-surface-alt px-4 py-3">الإجمالي</td>
                {locations.map((l) => <td key={l.id} className="px-3 py-3 text-center font-mono tabular-nums">{fmt(totals[l.id] ?? 0)}</td>)}
                <td className="bg-primary-soft px-3 py-3 text-center font-mono tabular-nums">{fmt(Object.values(totals).reduce((a, b) => a + b, 0))}</td>
              </tr>
            </tfoot>
          </table>
        </div>
      )}
    </section>
  );
}

/** دفتر حركات المخزون: كل حركة بمستندها والرصيد بعدها — أي رصيد يُتتبع إلى سببه (BR-09). */
export function MovementsScreen() {
  const [page, setPage] = useState(1);
  const [locationId, setLocationId] = useState("");
  const [type, setType] = useState<MovementType | "">("");
  const [search, setSearch] = useState("");
  const [submitted, setSubmitted] = useState("");
  const locations = useQuery({ queryKey: ["inventory", "locations"], queryFn: inventoryApi.locations });
  const movements = useQuery({
    queryKey: ["inventory", "movements", page, locationId, type, submitted],
    queryFn: () => inventoryApi.movements({ page, locationId, type, search: submitted }),
    placeholderData: (p) => p,
  });

  const columns: Column<MovementRow>[] = [
    { key: "at", header: "الوقت", value: (m) => m.occurredAtUtc, render: (m) => <span className="text-sm text-muted">{formatDateTime(m.occurredAtUtc)}</span> },
    { key: "product", header: "الصنف", value: (m) => m.productName, render: (m) => <span className="text-sm font-semibold">{m.productName}</span> },
    {
      key: "type", header: "الحركة", value: (m) => movementInfo[m.type].label,
      render: (m) => (
        <span className="space-y-0.5">
          <StatusBadge map={movementInfo} value={m.type} dot={false} />
          <span dir="ltr" className="block whitespace-nowrap text-end font-mono text-[11px] text-faint">{m.documentNumber}</span>
        </span>
      ),
    },
    { key: "loc", header: "الموقع", value: (m) => m.locationName, render: (m) => <span className="text-sm">{m.locationName}</span> },
    {
      key: "qty", header: "الكمية", value: (m) => m.quantity,
      render: (m) => (
        <span className={`inline-flex items-center gap-1 font-mono font-bold tabular-nums ${m.quantity >= 0 ? "text-success" : "text-danger"}`}>
          {m.quantity >= 0 ? <ArrowDownLeft className="size-3.5" /> : <ArrowUpRight className="size-3.5" />}{m.quantity > 0 ? `\u200E+${qty(m.quantity)}` : qty(m.quantity)}
        </span>
      ),
    },
    { key: "after", header: "الرصيد بعدها", value: (m) => m.balanceAfter, render: (m) => <span className="font-mono tabular-nums">{qty(m.balanceAfter)}</span> },
    { key: "by", header: "بواسطة", value: (m) => m.byName, hidden: true, render: (m) => <span className="text-xs text-muted">{m.byName}</span> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="دفتر حركات المخزون" breadcrumb={["المخزون", "الحركات"]} icon={<History className="size-5" />} subtitle="سجل إضافة فقط: الحركة لا تُعدَّل ولا تُحذف، والتصحيح حركة تسوية جديدة" />
      <DataTable columns={columns} rows={movements.data?.items} rowKey={(m) => m.id} total={movements.data?.totalCount} page={page} pageSize={25}
        onPageChange={setPage} isLoading={movements.isPending} error={movements.error ? errorMessage(movements.error) : null} emptyText="لا حركات." exportName="stock-movements"
        quickSearch={false}
        filters={<>
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={setSearch} placeholder="صنف أو رقم مستند…" onSubmit={() => { setSubmitted(search); setPage(1); }} /></div>
          <div className="w-48"><SelectInput aria-label="الموقع" value={locationId} onChange={(e) => { setLocationId(e.target.value); setPage(1); }} placeholder="كل المواقع" options={(locations.data ?? []).map((l) => ({ value: l.id, label: l.name }))} /></div>
          <div className="w-44"><SelectInput aria-label="نوع الحركة" value={type} onChange={(e) => { setType(e.target.value as MovementType | ""); setPage(1); }} placeholder="كل الحركات" options={Object.entries(movementInfo).map(([k, v]) => ({ value: k, label: v.label }))} /></div>
        </>} />
    </section>
  );
}
