import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { BadgePercent, Layers, Package, Plus, Power, ShoppingCart } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { formatDate } from "../archive/archive-api";
import { catalogApi, todayIso, type DiscountRule, type DiscountTarget } from "./catalog-api";

const targetLabels: Record<DiscountTarget, string> = { AllProducts: "كل الأصناف", Category: "فئة", Product: "صنف محدد" };
const targetIcons: Record<DiscountTarget, React.ReactNode> = {
  AllProducts: <ShoppingCart className="size-5" />,
  Category: <Layers className="size-5" />,
  Product: <Package className="size-5" />,
};

/**
 * قواعد الخصم الكمي (FR-04): يطبقها محرك التسعير تلقائياً عند البيع (S5).
 * كل قاعدة بطاقة تقرأ كجملة: «اشترِ 10 كراتين فأكثر من الألبان ← خصم 3%».
 */
export function DiscountsScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.catalog.pricesManage);
  const [creating, setCreating] = useState(false);

  const rules = useQuery({ queryKey: ["catalog", "discounts"], queryFn: catalogApi.discounts });
  const toggle = useAction({
    run: (r: DiscountRule) => catalogApi.setDiscountActive(r.id, !r.isActive),
    failure: "تعذر التنفيذ",
    invalidate: [["catalog", "discounts"]],
  });

  return (
    <section className="space-y-5">
      <PageHeader title="قواعد الخصم" breadcrumb={["المنتجات والأسعار", "قواعد الخصم"]} icon={<BadgePercent className="size-5" />}
        subtitle="خصومات كمية تُطبَّق تلقائياً. الخصم اليدوي فوق صلاحية المندوب يحتاج اعتماداً (BR-06)"
        actions={canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>قاعدة جديدة</Button>} />

      {rules.isPending && <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-48 !rounded-xl" />)}</div>}
      {rules.data?.length === 0 && <Card><EmptyState icon={<BadgePercent className="size-6" />} title="لا قواعد خصم بعد" /></Card>}

      <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
        {rules.data?.map((r, k) => (
          <article key={r.id} style={stagger(k)} className={`stagger lift relative overflow-hidden rounded-xl bg-surface p-5 shadow-card ring-1 ring-line ${r.isActive ? "" : "opacity-60"}`}>
            <div className="absolute -end-6 -top-6 grid size-24 place-items-center rounded-full bg-[var(--sr-section-catalog)]/10">
              <span dir="ltr" className="me-3 mt-3 text-2xl font-black text-[var(--sr-section-catalog)]">{r.discountPercent}%</span>
            </div>
            <div className="flex items-center gap-3">
              <span className="grid size-10 place-items-center rounded-xl bg-primary-soft text-primary">{targetIcons[r.target]}</span>
              <div>
                <h3 className="font-bold">{r.name}</h3>
                <p className="text-xs text-muted">{targetLabels[r.target]}</p>
              </div>
            </div>
            <p className="mt-4 rounded-lg bg-surface-alt px-3 py-2.5 text-sm leading-7">
              اشترِ <b className="tabular-nums">{r.minQuantity.toLocaleString("en-US")}</b> وحدة فأكثر من{" "}
              <b>{r.target === "AllProducts" ? "أي صنف" : r.target === "Category" ? `فئة ${r.category}` : r.productName}</b>{" "}
              ← خصم <b className="text-success"><bdi dir="ltr">{r.discountPercent}%</bdi></b>
            </p>
            <div className="mt-3 flex flex-wrap items-center gap-2 text-xs">
              {r.isCurrent ? <Badge tone="green" dot>سارية الآن</Badge> : <Badge tone="slate" dot>{r.isActive ? "خارج السريان" : "موقوفة"}</Badge>}
              <span className="text-muted">من {formatDate(r.validFrom)} {r.validTo ? `حتى ${formatDate(r.validTo)}` : ""}</span>
              {canManage && <Button size="sm" variant="ghost" className="ms-auto" icon={<Power className="size-3.5" />} onClick={() => toggle.mutate(r)}>{r.isActive ? "إيقاف" : "تفعيل"}</Button>}
            </div>
          </article>
        ))}
      </div>

      <CreateDiscountModal open={creating} onClose={() => setCreating(false)} />
    </section>
  );
}

const blank = { name: "", target: "Category" as DiscountTarget, category: "", productId: "", minQuantity: 10, discountPercent: 2, validFrom: todayIso(), validTo: "" };

function CreateDiscountModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [form, setForm] = useState(blank);
  const categories = useQuery({ queryKey: ["catalog", "categories"], queryFn: catalogApi.categories, enabled: open });
  const products = useQuery({ queryKey: ["catalog", "all-products"], queryFn: catalogApi.allProducts, enabled: open });

  useEffect(() => {
    if (open) setForm({ ...blank, validFrom: todayIso() });
  }, [open]);

  const save = useAction({
    run: () => catalogApi.createDiscount({
      name: form.name, target: form.target, category: form.target === "Category" ? form.category : null,
      productId: form.target === "Product" ? form.productId : null, minQuantity: Number(form.minQuantity),
      discountPercent: Number(form.discountPercent), validFrom: form.validFrom, validTo: form.validTo || null,
    }),
    success: "أُضيفت قاعدة الخصم",
    failure: "تعذر الحفظ",
    invalidate: [["catalog", "discounts"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={open} onClose={onClose} title="قاعدة خصم جديدة" submitLabel="حفظ"
      submitting={save.isPending} canSubmit={!!form.name.trim()} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <Field label="اسم القاعدة" required><TextInput value={form.name} onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))} placeholder="مثل: عرض الألبان الشهري" /></Field>
        <div className="grid grid-cols-3 gap-2">
          {(Object.keys(targetLabels) as DiscountTarget[]).map((t) => (
            <button key={t} type="button" onClick={() => setForm((f) => ({ ...f, target: t }))}
              className={`flex flex-col items-center gap-1.5 rounded-xl p-3 text-sm ring-1 transition ${form.target === t ? "bg-primary-soft font-bold text-primary ring-2 ring-primary" : "ring-line hover:bg-surface-alt"}`}>
              {targetIcons[t]}{targetLabels[t]}
            </button>
          ))}
        </div>
        {form.target === "Category" && (
          <Field label="الفئة"><SelectInput value={form.category} onChange={(e) => setForm((f) => ({ ...f, category: e.target.value }))} placeholder="اختر" options={(categories.data ?? []).map((c) => ({ value: c.name, label: c.name }))} /></Field>
        )}
        {form.target === "Product" && (
          <Field label="الصنف"><SelectInput value={form.productId} onChange={(e) => setForm((f) => ({ ...f, productId: e.target.value }))} placeholder="اختر" options={(products.data?.items ?? []).map((p) => ({ value: p.id, label: p.name }))} /></Field>
        )}
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="من كمية (وحدة بيع)"><TextInput dir="ltr" type="number" min={1} value={form.minQuantity} onChange={(e) => setForm((f) => ({ ...f, minQuantity: Number(e.target.value) }))} /></Field>
          <Field label="نسبة الخصم %"><TextInput dir="ltr" type="number" min={0.5} max={50} step="0.5" value={form.discountPercent} onChange={(e) => setForm((f) => ({ ...f, discountPercent: Number(e.target.value) }))} /></Field>
          <Field label="سارية من"><TextInput type="date" dir="ltr" value={form.validFrom} onChange={(e) => setForm((f) => ({ ...f, validFrom: e.target.value }))} /></Field>
          <Field label="حتى" hint="فارغ = مفتوحة"><TextInput type="date" dir="ltr" value={form.validTo} onChange={(e) => setForm((f) => ({ ...f, validTo: e.target.value }))} /></Field>
        </div>
      </div>
    </FormModal>
  );
}
