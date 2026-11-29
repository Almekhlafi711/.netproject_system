import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Copy, ListPlus, Plus, Power, Save, Star, Tags, Trash2, Undo2, Wand2 } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { formatDate } from "../archive/archive-api";
import { catalogApi, marginTone, money, todayIso, type PriceLine, type PriceList } from "./catalog-api";

interface EditLine extends PriceLine { dirty?: boolean }

const marginOf = (price: number, cost: number) => (price > 0 ? Math.round(((price - cost) / price) * 1000) / 10 : null);

/**
 * قوائم الأسعار (FR-04، BR-05): قائمة على اليمين ومحرر أسعار على اليسار.
 * التحرير مباشر في الجدول، والهامش يُحسب لحظياً، والسطر الذي يسمح حده الأدنى بالبيع دون التكلفة
 * يُعلَّم بتحذير (البيع بخسارة مسموح تقنياً لكنه قرار يجب أن يكون واعياً).
 */
export function PriceListsScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const canManage = can(user, Permissions.catalog.pricesManage);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [lines, setLines] = useState<EditLine[]>([]);
  const [adjust, setAdjust] = useState(0);
  const [adding, setAdding] = useState(false);

  const lists = useQuery({ queryKey: ["catalog", "price-lists"], queryFn: catalogApi.priceLists });
  const current = selectedId ?? lists.data?.[0]?.id ?? null;
  const detail = useQuery({ queryKey: ["catalog", "price-list", current], queryFn: () => catalogApi.priceList(current!), enabled: !!current });
  const products = useQuery({ queryKey: ["catalog", "all-products"], queryFn: catalogApi.allProducts, enabled: adding });

  useEffect(() => {
    if (detail.data) setLines(detail.data.lines);
  }, [detail.data]);

  const dirtyCount = lines.filter((l) => l.dirty).length + Math.abs((detail.data?.lines.length ?? 0) - lines.length);
  useShortcut(Shortcuts.save, () => dirtyCount > 0 && save.mutate(), { enabled: canManage });

  const save = useAction({
    run: () => catalogApi.savePrices(current!, lines.map((l) => ({ productId: l.productId, price: l.price, minPrice: l.minPrice }))),
    success: () => ["حُفظت الأسعار", "كل تغيير مسجل في سجل التدقيق."],
    failure: "تعذر الحفظ",
    invalidate: [["catalog"]],
  });

  const makeDefault = useMutation({
    mutationFn: (id: string) => catalogApi.setDefault(id),
    onSuccess: () => {
      toast.success("عُيّنت القائمة الافتراضية", "تُطبق على كل عميل غير مرتبط بقائمة.");
      void queryClient.invalidateQueries({ queryKey: ["catalog"] });
    },
  });
  const toggle = useAction({
    run: (l: PriceList) => catalogApi.setPriceListActive(l.id, !l.isActive),
    failure: "تعذر التنفيذ",
    invalidate: [["catalog"]],
  });

  const edit = (productId: string, key: "price" | "minPrice", value: number) =>
    setLines((ls) => ls.map((l) => {
      if (l.productId !== productId) return l;
      const next = { ...l, [key]: value, dirty: true };
      return { ...next, marginPercent: marginOf(next.price, next.standardCost), belowCost: next.minPrice < next.standardCost };
    }));

  const applyAdjust = () => {
    if (!adjust) return;
    const f = 1 + adjust / 100;
    setLines((ls) => ls.map((l) => {
      const price = Math.round(l.price * f);
      const minPrice = Math.round(l.minPrice * f);
      return { ...l, price, minPrice, marginPercent: marginOf(price, l.standardCost), belowCost: minPrice < l.standardCost, dirty: true };
    }));
    toast.info(`طُبّق تعديل ${adjust > 0 ? "+" : ""}${adjust}% على كل الأسعار`, "راجع ثم احفظ (Ctrl+S).");
  };

  const missing = useMemo(() => {
    const have = new Set(lines.map((l) => l.productId));
    return (products.data?.items ?? []).filter((p) => !have.has(p.id));
  }, [products.data, lines]);

  const invalid = lines.filter((l) => l.price <= 0 || l.minPrice <= 0 || l.minPrice > l.price);
  const header = detail.data?.header;

  return (
    <section className="space-y-5">
      <PageHeader title="قوائم الأسعار" breadcrumb={["المنتجات والأسعار", "قوائم الأسعار"]} icon={<Tags className="size-5" />}
        subtitle="لكل صنف سعر بيع وحد أدنى لا يُباع دونه (BR-05)"
        actions={canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>قائمة جديدة</Button>} />

      <div className="grid grid-cols-1 gap-5 xl:grid-cols-[300px_1fr]">
        {/* ===== القوائم ===== */}
        <div className="space-y-2">
          {lists.isPending && [0, 1, 2].map((k) => <Skeleton key={k} className="h-24 !rounded-xl" />)}
          {lists.data?.map((l, k) => (
            <button key={l.id} onClick={() => setSelectedId(l.id)} style={stagger(k)}
              className={`stagger lift block w-full rounded-xl p-4 text-start ring-1 ${current === l.id ? "bg-primary-soft ring-2 ring-primary" : "bg-surface ring-line"} ${l.isActive ? "" : "opacity-60"}`}>
              <div className="flex items-center justify-between gap-2">
                <b className="flex items-center gap-1.5">{l.isDefault && <Star className="size-4 fill-accent text-accent" />}{l.name}</b>
                <span dir="ltr" className="whitespace-nowrap font-mono text-xs text-faint">{l.code}</span>
              </div>
              <div className="mt-2 flex flex-wrap gap-1.5">
                {l.isCurrent ? <Badge tone="green" dot>سارية</Badge> : <Badge tone="slate" dot>{l.isActive ? "خارج السريان" : "موقوفة"}</Badge>}
                <Badge tone="blue">{l.linesCount} صنف</Badge>
                {l.averageMargin != null && <span className={`text-xs font-bold ${marginTone(l.averageMargin)}`}>هامش {l.averageMargin}%</span>}
              </div>
            </button>
          ))}
        </div>

        {/* ===== المحرر ===== */}
        <Card padded={false} className="min-w-0">
          {!header ? (
            detail.isPending && current ? <div className="p-5"><Skeleton className="h-64" /></div> : <EmptyState icon={<Tags className="size-6" />} title="لا قوائم أسعار بعد" />
          ) : (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line p-4">
                <div>
                  <h2 className="flex items-center gap-2 text-lg font-bold">{header.isDefault && <Star className="size-4 fill-accent text-accent" />}{header.name}</h2>
                  <p className="text-xs text-muted">سارية من {formatDate(header.validFrom)} {header.validTo ? `حتى ${formatDate(header.validTo)}` : "(مفتوحة)"} · {header.currency}</p>
                </div>
                {canManage && (
                  <div className="flex flex-wrap gap-2">
                    {!header.isDefault && <Button size="sm" icon={<Star className="size-3.5" />} onClick={() => makeDefault.mutate(header.id)}>جعلها افتراضية</Button>}
                    <Button size="sm" variant="ghost" icon={<Power className="size-3.5" />} onClick={() => toggle.mutate(header)}>{header.isActive ? "إيقاف" : "تفعيل"}</Button>
                  </div>
                )}
              </div>

              {canManage && (
                <div className="flex flex-wrap items-center gap-2 border-b border-line bg-surface-alt/50 px-4 py-2.5">
                  <Wand2 className="size-4 text-accent" />
                  <span className="text-sm">تعديل جماعي</span>
                  <TextInput dir="ltr" type="number" step="0.5" className="!w-24" value={adjust} onChange={(e) => setAdjust(Number(e.target.value))} aria-label="نسبة التعديل" />
                  <span className="text-sm text-muted">%</span>
                  <Button size="sm" onClick={applyAdjust} disabled={!adjust}>تطبيق</Button>
                  <Button size="sm" variant="ghost" icon={<ListPlus className="size-3.5" />} onClick={() => setAdding(true)}>إضافة أصناف</Button>
                  <div className="ms-auto flex items-center gap-2">
                    {dirtyCount > 0 && <Button size="sm" variant="ghost" icon={<Undo2 className="size-3.5" />} onClick={() => setLines(detail.data!.lines)}>تراجع</Button>}
                    <Button size="sm" variant="primary" icon={<Save className="size-3.5" />} loading={save.isPending} disabled={dirtyCount === 0 || invalid.length > 0} onClick={() => save.mutate()} title="Ctrl+S">
                      حفظ {dirtyCount > 0 && <span className="animate-pop rounded-full bg-white/25 px-1.5">{dirtyCount}</span>}
                    </Button>
                  </div>
                </div>
              )}
              {invalid.length > 0 && <p className="animate-in bg-danger-soft px-4 py-2 text-xs font-semibold text-danger">{invalid.length} سطر: الحد الأدنى أعلى من السعر أو قيمة صفرية (BR-05). صحّحها قبل الحفظ.</p>}

              <div className="overflow-auto">
                <table className="w-full text-sm">
                  <thead className="bg-surface-alt text-xs text-muted">
                    <tr>
                      <th className="px-4 py-2.5 text-start font-medium">الصنف</th>
                      <th className="px-3 py-2.5 text-start font-medium">التكلفة</th>
                      <th className="px-3 py-2.5 text-start font-medium">سعر البيع</th>
                      <th className="px-3 py-2.5 text-start font-medium">الحد الأدنى</th>
                      <th className="px-3 py-2.5 text-start font-medium">الهامش</th>
                      {canManage && <th />}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {lines.map((l) => {
                      const bad = l.price <= 0 || l.minPrice <= 0 || l.minPrice > l.price;
                      return (
                        <tr key={l.productId} className={`transition-colors ${bad ? "bg-danger-soft/60" : l.dirty ? "bg-warning-soft/40" : "hover:bg-surface-alt/60"}`}>
                          <td className="px-4 py-2">
                            <p className="font-semibold">{l.productName}</p>
                            <p className="text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{l.productCode}</span> · {l.category}</p>
                          </td>
                          <td className="px-3 py-2 font-mono tabular-nums text-muted">{money(l.standardCost)}</td>
                          <td className="px-3 py-2">
                            {canManage
                              ? <TextInput dir="ltr" type="number" min={1} value={l.price} onChange={(e) => edit(l.productId, "price", Number(e.target.value))} className="!w-28 !px-2 !py-1.5" aria-label={`سعر ${l.productName}`} />
                              : <span className="font-mono font-semibold tabular-nums">{money(l.price)}</span>}
                          </td>
                          <td className="px-3 py-2">
                            {canManage
                              ? <TextInput dir="ltr" type="number" min={1} value={l.minPrice} onChange={(e) => edit(l.productId, "minPrice", Number(e.target.value))} className="!w-28 !px-2 !py-1.5" aria-label={`الحد الأدنى ${l.productName}`} />
                              : <span className="font-mono tabular-nums">{money(l.minPrice)}</span>}
                          </td>
                          <td className="px-3 py-2">
                            <span className={`font-bold tabular-nums ${marginTone(l.marginPercent)}`}>{l.marginPercent ?? "—"}%</span>
                            {l.belowCost && <span className="ms-1.5 inline-flex items-center gap-1 text-[11px] font-semibold text-danger" title="الحد الأدنى يسمح بالبيع بخسارة"><AlertTriangle className="size-3" />دون التكلفة</span>}
                          </td>
                          {canManage && (
                            <td className="px-2">
                              <Button size="sm" variant="ghost" aria-label="إزالة من القائمة" icon={<Trash2 className="size-3.5" />} onClick={() => setLines((ls) => ls.filter((x) => x.productId !== l.productId))} />
                            </td>
                          )}
                        </tr>
                      );
                    })}
                    {lines.length === 0 && <tr><td colSpan={6} className="p-8 text-center text-faint">لا أصناف في القائمة. أضفها من «إضافة أصناف».</td></tr>}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </Card>
      </div>

      <Modal open={adding} onClose={() => setAdding(false)} title="إضافة أصناف للقائمة"
        footer={<Button onClick={() => setAdding(false)}>تم</Button>}>
        <ul className="max-h-96 divide-y divide-line overflow-auto">
          {missing.length === 0 && <li className="p-6 text-center text-sm text-faint">كل الأصناف النشطة موجودة في القائمة.</li>}
          {missing.map((p) => (
            <li key={p.id} className="flex items-center justify-between gap-3 py-2">
              <span><b className="text-sm">{p.name}</b> <span className="text-xs text-faint">تكلفة {money(p.standardCost)}</span></span>
              <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => {
                // سعر مقترح: التكلفة + 15%، والحد الأدنى التكلفة + 5%
                const price = Math.round(p.standardCost * 1.15);
                const min = Math.round(p.standardCost * 1.05);
                setLines((ls) => [...ls, {
                  productId: p.id, productCode: p.code, productName: p.name, category: p.category, unit: p.unit, standardCost: p.standardCost,
                  price, minPrice: min, marginPercent: marginOf(price, p.standardCost), belowCost: false, dirty: true,
                }]);
              }}>إضافة</Button>
            </li>
          ))}
        </ul>
      </Modal>

      <CreateListModal open={creating} onClose={() => setCreating(false)} lists={lists.data ?? []} onCreated={setSelectedId} />
    </section>
  );
}

const blankList = { code: "", name: "", currency: "YER", validFrom: todayIso(), validTo: "", copyFromId: "", adjustPercent: 0 };

function CreateListModal({ open, onClose, lists, onCreated }: { open: boolean; onClose: () => void; lists: PriceList[]; onCreated: (id: string) => void }) {
  const [form, setForm] = useState(blankList);
  useEffect(() => {
    if (open) setForm({ ...blankList, validFrom: todayIso() });
  }, [open]);

  const save = useAction({
    run: () => catalogApi.createPriceList({ ...form, validTo: form.validTo || null, copyFromId: form.copyFromId || null, adjustPercent: Number(form.adjustPercent) }),
    success: "أُنشئت القائمة",
    failure: "تعذر الإنشاء",
    invalidate: [["catalog"]],
    onSuccess: (id) => {
      onCreated(id);
      onClose();
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title="قائمة أسعار جديدة" submitLabel="إنشاء"
      submitting={save.isPending} canSubmit={!!form.code && !!form.name} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field label="الرمز" required><TextInput dir="ltr" value={form.code} onChange={(e) => setForm((f) => ({ ...f, code: e.target.value.toUpperCase() }))} placeholder="HRC" /></Field>
        <Field label="الاسم" required><TextInput value={form.name} onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))} placeholder="أسعار المطاعم" /></Field>
        <Field label="سارية من"><TextInput type="date" dir="ltr" value={form.validFrom} onChange={(e) => setForm((f) => ({ ...f, validFrom: e.target.value }))} /></Field>
        <Field label="حتى" hint="فارغ = مفتوحة"><TextInput type="date" dir="ltr" value={form.validTo} onChange={(e) => setForm((f) => ({ ...f, validTo: e.target.value }))} /></Field>
        <Field label="نسخ الأسعار من" hint="اختياري — يوفّر إدخال الأسعار يدوياً">
          <SelectInput value={form.copyFromId} onChange={(e) => setForm((f) => ({ ...f, copyFromId: e.target.value }))} placeholder="— قائمة فارغة —" options={lists.map((l) => ({ value: l.id, label: l.name }))} />
        </Field>
        {form.copyFromId && (
          <Field label="مع تعديل بنسبة %" hint="مثلاً 8 = أعلى بـ 8%">
            <div className="flex items-center gap-2"><Copy className="size-4 text-faint" /><TextInput dir="ltr" type="number" step="0.5" value={form.adjustPercent} onChange={(e) => setForm((f) => ({ ...f, adjustPercent: Number(e.target.value) }))} /></div>
          </Field>
        )}
      </div>
    </FormModal>
  );
}
