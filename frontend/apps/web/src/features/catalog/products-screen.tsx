import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Boxes, Layers, Package, Pencil, Percent, Plus, Power, Save, Tag, TrendingDown } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { useAction } from "../../lib/use-action";
import { useListState } from "../../lib/use-list-state";
import { Button } from "../../components/ui/button";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, StatusBadge, TextInput, type StatusInfo } from "../../components/ui/fields";
import { FilterChips } from "../../components/ui/filter-chips";
import { FormModal, FormSection } from "../../components/ui/form-modal";
import { ListSearch } from "../../components/ui/list-tools";
import { PageHeader } from "../../components/ui/page-header";
import { stagger } from "../../components/ui/motion";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { catalogApi, marginTone, money, type Product, type ProductInput } from "./catalog-api";

/**
 * الأصناف (FR-04): كل صنف بتكلفته المعيارية وسعر القائمة الافتراضية وهامش ربحه.
 * الهامش الملوّن يكشف فوراً الأصناف ضعيفة الربحية — جوهر فكرة المنصة: لا يكفي أن نبيع، المهم كم نربح.
 */
export function ProductsScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.catalog.manage);
  const list = useListState({ category: "" });
  const { page, filters: f, query } = list;
  const [editing, setEditing] = useState<Product | "new" | null>(null);

  useShortcut(Shortcuts.new, () => setEditing("new"), { enabled: canManage });

  const stats = useQuery({ queryKey: ["catalog", "stats"], queryFn: catalogApi.stats });
  const categories = useQuery({ queryKey: ["catalog", "categories"], queryFn: catalogApi.categories });
  const products = useQuery({
    queryKey: ["catalog", "products", page, query, f.category],
    queryFn: () => catalogApi.products({ page, search: query, category: f.category }),
    placeholderData: (p) => p,
  });

  const toggle = useAction({
    run: (p: Product) => catalogApi.setProductActive(p.id, !p.isActive),
    success: (_, p) => (p.isActive ? `أُوقف ${p.name}` : `فُعّل ${p.name}`),
    failure: "تعذر تغيير حالة الصنف",
    invalidate: [["catalog"]],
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
    { key: "cost", header: "التكلفة", value: (p) => p.standardCost, hidden: true, render: (p) => <span className="font-mono text-sm tabular-nums">{money(p.standardCost)}</span> },
    { key: "price", header: "سعر الجملة", value: (p) => p.defaultPrice ?? "", render: (p) => <span className="font-mono text-sm font-semibold tabular-nums">{money(p.defaultPrice)}</span> },
    {
      key: "margin", header: "الهامش", value: (p) => p.marginPercent ?? "",
      render: (p) => p.marginPercent === null ? <span className="text-faint">—</span> : (
        <div className="flex min-w-28 items-center gap-2">
          <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt">
            <span className={`block h-full rounded-full ${p.marginPercent < 5 ? "bg-danger" : p.marginPercent < 10 ? "bg-warning" : "bg-success"}`} style={{ width: `${Math.min(100, Math.max(4, p.marginPercent * 3))}%` }} />
          </span>
          <span className={`w-12 text-end text-sm font-bold tabular-nums ${marginTone(p.marginPercent)}`}>{p.marginPercent}%</span>
        </div>
      ),
    },
    { key: "status", header: "الحالة", value: (p) => (p.isActive ? "نشط" : "موقوف"), render: (p) => <StatusBadge map={activeInfo} value={p.isActive ? "on" : "off"} /> },
    ...(canManage ? [{
      key: "actions", header: "", isAction: true,
      render: (p: Product) => (
        <div className="flex justify-end gap-1">
          <Button size="sm" variant="ghost" aria-label="تعديل" icon={<Pencil className="size-3.5" />} onClick={() => setEditing(p)} />
          <Button size="sm" variant="ghost" aria-label={p.isActive ? "إيقاف" : "تفعيل"} icon={<Power className="size-3.5" />} onClick={() => toggle.mutate(p)} />
        </div>
      ),
    } satisfies Column<Product>] : []),
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الأصناف" breadcrumb={["المنتجات والأسعار", "الأصناف"]} icon={<Package className="size-5" />}
        subtitle={`${stats.data?.total ?? 0} صنف في ${stats.data?.categories ?? 0} فئات`}
        actions={canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setEditing("new")} title="F2">صنف جديد</Button>} />

      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="أصناف نشطة" value={stats.data?.active ?? 0} hint={`من ${stats.data?.total ?? 0}`} icon={<Boxes className="size-5" />} tone="success" />
        <StatCard className="stagger" style={stagger(1)} label="الفئات" value={stats.data?.categories ?? 0} icon={<Layers className="size-5" />} />
        <StatCard className="stagger" style={stagger(2)} label="متوسط هامش الجملة" value={stats.data?.averageMargin != null ? `${stats.data.averageMargin}%` : "—"} hint="من سعر القائمة الافتراضية" icon={<Percent className="size-5" />} tone="info" />
        <StatCard className="stagger" style={stagger(3)} label="أصناف هامشها دون 10%" value={stats.data?.lowMargin ?? 0} hint="راجع تسعيرها أو تكلفتها" icon={<TrendingDown className="size-5" />} tone="danger" />
      </div>

      <FilterChips allLabel="كل الفئات" total={stats.data?.total} value={f.category} onChange={(v) => list.set("category", v)}
        options={(categories.data ?? []).map((c) => ({ value: c.name, label: c.name, count: c.count }))} />

      <DataTable columns={columns} rows={products.data?.items} rowKey={(p) => p.id} total={products.data?.totalCount} page={page} pageSize={list.pageSize}
        onPageChange={list.setPage} isLoading={products.isPending} error={products.error ? errorMessage(products.error) : null}
        onRowOpen={canManage ? (p) => setEditing(p) : undefined} emptyText="لا أصناف مطابقة." exportName="products"
        quickSearch={false} filters={<ListSearch list={list} placeholder="الاسم أو الرمز أو الباركود…" />} />

      <ProductModal editing={editing} onClose={() => setEditing(null)} categories={categories.data?.map((c) => c.name) ?? []} />
    </section>
  );
}

const activeInfo: Record<"on" | "off", StatusInfo> = { on: { label: "نشط", tone: "green" }, off: { label: "موقوف", tone: "slate" } };

const blank: ProductInput = { code: "", name: "", category: "", unit: "كرتون", packSize: 12, standardCost: 0, taxRate: 0, barcode: "", brand: "" };

function ProductModal({ editing, onClose, categories }: { editing: Product | "new" | null; onClose: () => void; categories: string[] }) {
  const [form, setForm] = useState<ProductInput>(blank);
  useEffect(() => {
    if (editing === "new") setForm(blank);
    else if (editing) setForm({ ...editing });
  }, [editing]);

  const isNew = editing === "new";
  const save = useAction({
    run: () => (isNew ? catalogApi.createProduct(form).then(() => undefined) : catalogApi.updateProduct((editing as Product).id, form)),
    success: () => (isNew ? `أُضيف الصنف ${form.name}` : `حُفظ ${form.name}`),
    failure: "تعذر حفظ الصنف",
    invalidate: [["catalog"]],
    onSuccess: onClose,
  });

  const set = <K extends keyof ProductInput>(k: K, v: ProductInput[K]) => setForm((f) => ({ ...f, [k]: v }));
  // الهامش يُحسب لحظياً من سعر القائمة الافتراضية: أثر تغيير التكلفة ظاهر قبل الحفظ
  const price = editing && editing !== "new" ? editing.defaultPrice : null;
  const margin = price && price > 0 ? Math.round(((price - form.standardCost) / price) * 1000) / 10 : null;

  return (
    <FormModal open={!!editing} onClose={onClose} title={isNew ? "صنف جديد" : `تعديل ${(editing as Product | null)?.name ?? ""}`}
      submitLabel="حفظ" submitIcon={<Save className="size-4" />} submitting={save.isPending} onSubmit={() => save.mutate()}
      canSubmit={!!form.name.trim() && !!form.category.trim() && (!isNew || !!form.code?.trim())}
      summary={margin !== null && <span>الهامش على سعر الجملة <b className={`tabular-nums ${marginTone(margin)}`}>{margin}%</b></span>}>
      <FormSection title="التعريف" icon={<Tag />}>
        {isNew && <Field label="رمز الصنف" required hint="حروف لاتينية وأرقام، مثل BEV-010"><TextInput dir="ltr" value={form.code} onChange={(e) => set("code", e.target.value.toUpperCase())} /></Field>}
        <Field label="اسم الصنف" required><TextInput value={form.name} onChange={(e) => set("name", e.target.value)} /></Field>
        <Field label="الفئة" required>
          <TextInput list="product-categories" value={form.category} onChange={(e) => set("category", e.target.value)} />
          <datalist id="product-categories">{categories.map((c) => <option key={c} value={c} />)}</datalist>
        </Field>
        <Field label="العلامة التجارية"><TextInput value={form.brand ?? ""} onChange={(e) => set("brand", e.target.value)} /></Field>
        <Field label="الباركود"><TextInput dir="ltr" value={form.barcode ?? ""} onChange={(e) => set("barcode", e.target.value)} /></Field>
      </FormSection>
      <FormSection title="الوحدة والتكلفة" icon={<Boxes />} hint="التكلفة أساس ربحية الصنف، تُثبَّت على الفاتورة لحظة البيع (BR-15)">
        <Field label="وحدة البيع"><TextInput value={form.unit} onChange={(e) => set("unit", e.target.value)} /></Field>
        <Field label="عدد الحبات في الوحدة"><TextInput dir="ltr" type="number" min={1} value={form.packSize} onChange={(e) => set("packSize", Number(e.target.value))} /></Field>
        <Field label="التكلفة المعيارية (ريال)"><TextInput dir="ltr" type="number" min={0} value={form.standardCost} onChange={(e) => set("standardCost", Number(e.target.value))} /></Field>
        <Field label="نسبة الضريبة %"><TextInput dir="ltr" type="number" min={0} max={100} value={form.taxRate} onChange={(e) => set("taxRate", Number(e.target.value))} /></Field>
      </FormSection>
    </FormModal>
  );
}
