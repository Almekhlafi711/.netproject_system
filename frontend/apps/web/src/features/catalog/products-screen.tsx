import { useQuery } from "@tanstack/react-query";
import { Boxes, Layers, Package, Percent, TrendingDown } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { useCanSeeCost } from "../../lib/auth";
import { useListState } from "../../lib/use-list-state";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, StatusBadge, type StatusInfo } from "../../components/ui/fields";
import { FilterChips } from "../../components/ui/filter-chips";
import { ListSearch } from "../../components/ui/list-tools";
import { PageHeader } from "../../components/ui/page-header";
import { stagger } from "../../components/ui/motion";
import { SyncInfo } from "../../components/ui/sync-info";
import { catalogApi, marginTone, money, type Product } from "./catalog-api";

/** الهامش شريطاً ملوّناً: يكشف فوراً الأصناف ضعيفة الربحية. */
const marginColumn: Column<Product> = {
  key: "margin", header: "الهامش", value: (p) => p.marginPercent ?? "",
  render: (p) => p.marginPercent == null ? <span className="text-faint">—</span> : (
    <div className="flex min-w-28 items-center gap-2">
      <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt">
        <span className={`block h-full rounded-full ${p.marginPercent < 5 ? "bg-danger" : p.marginPercent < 10 ? "bg-warning" : "bg-success"}`} style={{ width: `${Math.min(100, Math.max(4, p.marginPercent * 3))}%` }} />
      </span>
      <span className={`w-12 text-end text-sm font-bold tabular-nums ${marginTone(p.marginPercent)}`}>{p.marginPercent}%</span>
    </div>
  ),
};

const costColumn: Column<Product> = {
  key: "cost", header: "التكلفة", value: (p) => p.standardCost ?? "", hidden: true,
  render: (p) => <span className="font-mono text-sm tabular-nums">{money(p.standardCost)}</span>,
};

/**
 * الأصناف (FR-04): نسخة قراءة من الـ ERP (ADR-0009) بمصدر كل صنف وآخر مزامنة له، كل صنف بسعر القائمة الافتراضية، وبتكلفته
 * وهامش ربحه لمن يملك catalog.cost.read وحده (F3.13): الخادم لا يرسلهما لغيره، فلا تظهر أعمدتهما ولا بطاقاتهما.
 * الهامش الملوّن يكشف فوراً الأصناف ضعيفة الربحية — جوهر فكرة المنصة: لا يكفي أن نبيع، المهم كم نربح.
 */
export function ProductsScreen() {
  const list = useListState({ category: "" });
  const { page, filters: f, query } = list;
  const seeCost = useCanSeeCost();

  const stats = useQuery({ queryKey: ["catalog", "stats"], queryFn: catalogApi.stats });
  const categories = useQuery({ queryKey: ["catalog", "categories"], queryFn: catalogApi.categories });
  const products = useQuery({
    queryKey: ["catalog", "products", page, query, f.category],
    queryFn: () => catalogApi.products({ page, search: query, category: f.category }),
    placeholderData: (p) => p,
  });

  const columns: Column<Product>[] = [
    {
      key: "name", header: "الصنف", value: (p) => p.name,
      render: (p) => (
        <div className="flex items-center gap-3">
          <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-[var(--sr-section-catalog)]/10 text-[var(--sr-section-catalog)]"><Package className="size-4" /></span>
          <div className="min-w-0">
            <p className="truncate font-semibold">{p.name}</p>
            <p className="text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{p.code}</span> · {p.unit} × {p.packSize}</p>
          </div>
        </div>
      ),
    },
    { key: "category", header: "الفئة", value: (p) => p.category, render: (p) => <Badge tone="violet">{p.category}</Badge> },
    { key: "unit", header: "الوحدة", value: (p) => `${p.unit} × ${p.packSize}`, hidden: true, render: (p) => <span className="text-sm text-muted">{p.unit} × {p.packSize}</span> },
    { key: "barcode", header: "الباركود", value: (p) => p.barcode ?? "", hidden: true, render: (p) => <span dir="ltr" className="whitespace-nowrap font-mono text-xs">{p.barcode ?? "—"}</span> },
    ...(seeCost ? [costColumn] : []),
    { key: "price", header: "سعر الجملة", value: (p) => p.defaultPrice ?? "", render: (p) => <span className="font-mono text-sm font-semibold tabular-nums">{money(p.defaultPrice)}</span> },
    ...(seeCost ? [marginColumn] : []),
    { key: "status", header: "الحالة", value: (p) => (p.isActive ? "نشط" : "موقوف"), render: (p) => <StatusBadge map={activeInfo} value={p.isActive ? "on" : "off"} /> },
    { key: "source", header: "المصدر", value: (p) => p.sourceSystem ?? "يدوي", render: (p) => <SyncInfo source={p.sourceSystem} syncedAtUtc={p.syncedAtUtc} /> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الأصناف" breadcrumb={["المنتجات والأسعار", "الأصناف"]} icon={<Package className="size-5" />}
        subtitle={`${stats.data?.total ?? 0} صنف في ${stats.data?.categories ?? 0} فئات`} />

      <div className={`grid grid-cols-2 gap-3 ${seeCost ? "xl:grid-cols-4" : ""}`}>
        <StatCard className="stagger" style={stagger(0)} label="أصناف نشطة" value={stats.data?.active ?? 0} hint={`من ${stats.data?.total ?? 0}`} icon={<Boxes className="size-5" />} tone="success" />
        <StatCard className="stagger" style={stagger(1)} label="الفئات" value={stats.data?.categories ?? 0} icon={<Layers className="size-5" />} />
        {seeCost && <>
          <StatCard className="stagger" style={stagger(2)} label="متوسط هامش الجملة" value={stats.data?.averageMargin != null ? `${stats.data.averageMargin}%` : "—"} hint="من سعر القائمة الافتراضية" icon={<Percent className="size-5" />} tone="info" />
          <StatCard className="stagger" style={stagger(3)} label="أصناف هامشها دون 10%" value={stats.data?.lowMargin ?? "—"} hint="راجع تسعيرها أو تكلفتها" icon={<TrendingDown className="size-5" />} tone="danger" />
        </>}
      </div>

      <FilterChips allLabel="كل الفئات" total={stats.data?.total} value={f.category} onChange={(v) => list.set("category", v)}
        options={(categories.data ?? []).map((c) => ({ value: c.name, label: c.name, count: c.count }))} />

      <DataTable columns={columns} rows={products.data?.items} rowKey={(p) => p.id} total={products.data?.totalCount} page={page} pageSize={list.pageSize}
        onPageChange={list.setPage} isLoading={products.isPending} error={products.error ? errorMessage(products.error) : null}
        emptyText="لا أصناف مطابقة." exportName="products"
        quickSearch={false} filters={<ListSearch list={list} placeholder="الاسم أو الرمز أو الباركود…" />} />
    </section>
  );
}

const activeInfo: Record<"on" | "off", StatusInfo> = { on: { label: "نشط", tone: "green" }, off: { label: "موقوف", tone: "slate" } };
