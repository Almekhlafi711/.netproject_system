import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Ban, FileUser, Map as MapIcon, MapPin, MapPinOff, Phone, Plus, Rows3, Store, UserX, Users } from "lucide-react";
import { fmtDate } from "../../lib/format";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SelectInput, StatusBadge, type StatusInfo } from "../../components/ui/fields";
import { FilterChips } from "../../components/ui/filter-chips";
import { ListSearch } from "../../components/ui/list-tools";
import { PageHeader } from "../../components/ui/page-header";
import { FilterMenu } from "../../components/ui/popover";
import { Segmented } from "../../components/ui/segmented";
import { useListState } from "../../lib/use-list-state";
import { stagger } from "../../components/ui/motion";
import { LazyMap } from "../../components/map/lazy-map";
import { useWorkspace } from "../../workspace/workspace";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { initials } from "../messages/messages-api";
import { money } from "../catalog/catalog-api";
import { CustomerFormModal } from "./customer-form";
import { customersApi, segmentOf, segments, termsLabel, type CustomerItem, type Segment } from "./customers-api";

const customerStatusInfo: Record<string, StatusInfo> = { Active: { label: "نشط", tone: "green" }, Suspended: { label: "موقوف", tone: "red" } };
const statusOptions = [{ value: "", label: "الكل" }, { value: "Active", label: "نشط" }, { value: "Suspended", label: "موقوف" }] as const;

/** فتح ملف العميل (360°) في تبويب مستقل خاص به، مثل فتح مستند في أونكس. */
export function useOpenCustomer() {
  const { open } = useWorkspace();
  return (c: { id: string; name: string }) => open({ key: `crm.customer:${c.id}`, screen: "crm.customer", title: c.name, params: { id: c.id } });
}

/**
 * قائمة العملاء (FR-02): مؤشرات، رقاقات الشرائح، فلاتر، وعرضان — جدول أو خريطة.
 * القائمة تعرض فقط ما يسمح به نطاقك (المندوب يرى عملاءه، المشرف فريقه...).
 */
export function CustomersScreen() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const openCustomer = useOpenCustomer();
  const canSell = can(user, Permissions.sales.invoiceCreate) && can(user, Permissions.field.execute);
  const canManage = can(user, Permissions.customers.manage);
  // المندوب يرى عملاءه فقط، ففلتر «المندوب» لا معنى له عنده
  const isRep = user?.scopeLevel === "Own";
  const [view, setView] = useState<"table" | "map">("table");
  const list = useListState({ segment: "" as Segment | "", status: "", repId: "", unassigned: false }, 15);
  const { page, filters: f } = list;
  const [creating, setCreating] = useState(false);

  useShortcut(Shortcuts.new, () => setCreating(true), { enabled: canManage });

  const stats = useQuery({ queryKey: ["crm", "stats"], queryFn: customersApi.stats });
  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps });
  const filters = { search: list.query, segment: f.segment, status: f.status, repId: f.repId, unassigned: f.unassigned || undefined };
  const result = useQuery({
    queryKey: ["crm", "customers", page, filters, view],
    queryFn: () => customersApi.list({ ...filters, page: view === "map" ? 1 : page, pageSize: view === "map" ? 200 : list.pageSize }),
    placeholderData: (prev) => prev,
  });

  const counts = useMemo(() => Object.fromEntries((stats.data?.bySegment ?? []).map((s) => [s.segment, s.count])), [stats.data]);

  const columns: Column<CustomerItem>[] = [
    {
      key: "name", header: "العميل", value: (c) => c.name,
      render: (c) => {
        const seg = segmentOf(c.segment);
        return (
          <div className="flex items-center gap-3">
            <span className="grid size-9 shrink-0 place-items-center rounded-xl text-xs font-bold text-white" style={{ background: seg.color }}>{initials(c.name)}</span>
            <div className="min-w-0">
              <p className="truncate font-semibold">{c.name}</p>
              <p className="text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{c.code}</span> · {seg.label}</p>
            </div>
          </div>
        );
      },
    },
    {
      key: "contact", header: "التواصل", value: (c) => c.phone ?? "", mobile: false,
      render: (c) => (
        <span className="text-sm">
          <span className="block">{c.contactPerson ?? "—"}</span>
          {c.phone && <a href={`tel:${c.phone}`} onClick={(e) => e.stopPropagation()} dir="ltr" className="inline-flex items-center gap-1 font-mono text-xs text-primary hover:underline"><Phone className="size-3" />{c.phone}</a>}
        </span>
      ),
    },
    { key: "territory", header: "المنطقة", value: (c) => c.territoryName ?? "", render: (c) => <span className="text-sm text-muted">{c.territoryName ?? "—"}</span>, hidden: true },
    {
      key: "balance", header: "الرصيد", value: (c) => c.balance,
      render: (c) => (
        <span className="text-sm">
          <b className={`block font-mono tabular-nums ${c.overdue > 0 ? "text-danger" : ""}`}>{money(c.balance)}</b>
          <span className="text-[11px] text-muted">{c.overdue > 0 ? `متأخر ${money(c.overdue)}` : c.lastSale ? `آخر بيع ${fmtDate(c.lastSale, { day: "numeric", month: "short" })}` : "لا مبيعات"}</span>
        </span>
      ),
    },
    {
      key: "rep", header: "المندوب", hidden: isRep, value: (c) => c.currentRepName ?? "",
      render: (c) => c.currentRepName
        ? <span className="inline-flex items-center gap-2 text-sm"><span className="grid size-6 place-items-center rounded-full bg-primary-soft text-[10px] font-bold text-primary">{initials(c.currentRepName)}</span>{c.currentRepName}</span>
        : <Badge tone="amber">بلا مندوب</Badge>,
    },
    { key: "credit", header: "الحد الائتماني", value: (c) => c.creditLimit, hidden: true, render: (c) => <span className="font-mono text-sm tabular-nums">{money(c.creditLimit)}</span> },
    { key: "terms", header: "السداد", value: (c) => termsLabel(c.paymentTermDays), hidden: true, render: (c) => <span className="text-sm text-muted">{termsLabel(c.paymentTermDays)}</span> },
    {
      key: "status", header: "الحالة", value: (c) => (c.status === "Active" ? "نشط" : "موقوف"),
      render: (c) => (
        <span className="flex items-center gap-2">
          <StatusBadge map={customerStatusInfo} value={c.status} />
          {!c.hasLocation && <span title="بلا موقع على الخريطة"><MapPinOff className="size-3.5 text-warning" /></span>}
        </span>
      ),
    },
    {
      key: "actions", header: "إجراء", isAction: true,
      render: (c) => (
        <span className="flex items-center gap-1.5" onClick={(e) => e.stopPropagation()}>
          <Button size="sm" variant="ghost" icon={<FileUser className="size-3.5" />} onClick={() => openCustomer(c)}>ملف العميل</Button>
          {canSell && c.status === "Active" && (
            // البيع يبدأ بزيارة موثقة الموقع عند العميل (BR-12)، فالزر يفتح رحلة اليوم لتسجيل الوصول ثم البيع
            <Button size="sm" variant="primary" icon={<MapPin className="size-3.5" />} onClick={() => open({ key: "field.my", screen: "field.my", title: "رحلتي اليوم", params: { customerId: c.id } })}>زيارة وبيع</Button>
          )}
        </span>
      ),
    },
  ];

  const points = useMemo(
    () => (result.data?.items ?? [])
      .filter((c) => c.latitude != null && c.longitude != null)
      .map((c) => ({
        id: c.id, lat: c.latitude!, lng: c.longitude!, color: segmentOf(c.segment).color, muted: c.status !== "Active",
        title: c.name, subtitle: `${segmentOf(c.segment).label} · ${c.currentRepName ?? "بلا مندوب"}`,
      })),
    [result.data],
  );

  let i = 0;
  return (
    <section className="space-y-5">
      <PageHeader
        title={isRep ? "عملائي" : "العملاء"}
        breadcrumb={["العملاء", isRep ? "عملائي" : "قائمة العملاء"]}
        subtitle={`${stats.data?.total ?? 0} عميل ضمن نطاقك · ${stats.data?.newThisMonth ?? 0} جديد هذا الشهر`}
        icon={<Store className="size-5" />}
        actions={<>
          <Segmented aria-label="طريقة العرض" value={view} onChange={setView} options={[
            { value: "table", label: <><Rows3 className="size-3.5" />جدول</> },
            { value: "map", label: <><MapIcon className="size-3.5" />خريطة</> },
          ]} />
          {canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)} title="F2">عميل جديد</Button>}
        </>}
      />

      <div className={`grid grid-cols-2 gap-3 ${isRep ? "lg:grid-cols-3" : "lg:grid-cols-4"}`}>
        <StatCard className="stagger" style={stagger(i++)} label="العملاء النشطون" value={stats.data?.active ?? 0} hint={`من ${stats.data?.total ?? 0}`} icon={<Users className="size-5" />} tone="success"
          onClick={() => list.set("status", "Active")} />
        <StatCard className="stagger" style={stagger(i++)} label="موقوفون" value={stats.data?.suspended ?? 0} hint="لا بيع لهم حتى إعادة التفعيل" icon={<Ban className="size-5" />} tone="danger"
          onClick={() => list.set("status", "Suspended")} />
        {!isRep && <StatCard className="stagger" style={stagger(i++)} label="بلا مندوب" value={stats.data?.unassigned ?? 0} hint="بحاجة لإسناد" icon={<UserX className="size-5" />} tone="warning"
          onClick={() => list.set("unassigned", true)} />}
        <StatCard className="stagger" style={stagger(i++)} label="بلا موقع" value={stats.data?.withoutLocation ?? 0} hint="لا يمكن التحقق من زياراتهم" icon={<MapPinOff className="size-5" />} tone="info" />
      </div>

      {/* رقاقات الشرائح: فلتر بنقرة مع عدد كل شريحة */}
      <div className="flex flex-wrap gap-2">
        <FilterChips allLabel="كل الشرائح" total={stats.data?.total} value={f.segment} onChange={(v) => list.set("segment", v)}
          options={segments.map((sg) => ({ value: sg.value, label: sg.label, count: counts[sg.value] ?? 0, color: sg.color }))} />
      </div>

      {view === "table" ? (
        <>
          <DataTable columns={columns} rows={result.data?.items} rowKey={(c) => c.id} total={result.data?.totalCount} page={page} pageSize={list.pageSize}
            onPageChange={list.setPage} isLoading={result.isPending} error={result.error ? errorMessage(result.error) : null}
            onRowOpen={openCustomer} emptyText="لا يوجد عملاء مطابقون." exportName="customers" quickSearch={false}
            filters={<>
              <ListSearch list={list} placeholder="الاسم أو الرمز أو الهاتف…" />
              <Segmented options={statusOptions} value={f.status} onChange={(v) => list.set("status", v)} aria-label="حالة العميل" />
              {!isRep && (
                <FilterMenu active={list.activeCount(["repId", "unassigned"])} onClear={() => list.reset(["repId", "unassigned"])}>
                  <Field label="المندوب">
                    <SelectInput value={f.unassigned ? "__none" : f.repId} placeholder="الكل"
                      onChange={(e) => { list.set("unassigned", e.target.value === "__none"); list.set("repId", e.target.value === "__none" ? "" : e.target.value); }}
                      options={[{ value: "__none", label: "— بلا مندوب —" }, ...(reps.data ?? []).map((r) => ({ value: r.repId, label: `${r.name} (${r.customers})` }))]} />
                  </Field>
                </FilterMenu>
              )}
            </>} />
        </>
      ) : (
        <div className="space-y-2">
          <LazyMap height={560} points={points} onSelect={(id) => { const c = result.data?.items.find((x) => x.id === id); if (c) openCustomer(c); }} />
          <div className="flex flex-wrap items-center gap-4 text-xs text-muted">
            {segments.map((s) => <span key={s.value} className="flex items-center gap-1.5"><span className="size-2.5 rounded-full" style={{ background: s.color }} />{s.label}</span>)}
            <span className="ms-auto">{points.length} عميل على الخريطة · انقر على أي نقطة لفتح ملفه</span>
          </div>
        </div>
      )}

      <CustomerFormModal open={creating} onClose={() => setCreating(false)} onSaved={(id, name) => openCustomer({ id, name })} />
    </section>
  );
}
