import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Info, Save, Star, Tags, Undo2, Wand2 } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, TextInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { SyncInfo } from "../../components/ui/sync-info";
import { toast } from "../../components/ui/toast";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { formatDate } from "../archive/archive-api";
import { catalogApi, marginTone, money, type PriceLine } from "./catalog-api";

interface EditLine extends PriceLine { dirty?: boolean }

/** الحد الأدنى صالح إذا كان موجباً ولا يتجاوز سعر البيع (BR-05). */
const validMin = (l: PriceLine) => l.minPrice > 0 && l.minPrice <= l.price;

/** يعيد حساب «دون التكلفة» بعد تعديل الحد؛ ويبقى null لمن لا يرى التكلفة. */
const withMin = (l: EditLine, minPrice: number): EditLine => ({
  ...l, minPrice, dirty: true, belowCost: l.standardCost === null ? null : minPrice < l.standardCost,
});

/**
 * قوائم الأسعار (FR-04، BR-05): القوائم وأسعارها نسخة قراءة من نظام الشركة (ERP) تصل بالمزامنة (ADR-0009)، فلا إنشاء ولا
 * تعديل سعر ولا إضافة أصناف هنا. وما تملكه المنصة (D3.1): الحد الأدنى لسعر كل صنف، لا يبيع المندوب دونه. يُحرَّر مباشرة في
 * الجدول أو جماعياً كنسبة من سعر البيع، والسطر الذي يسمح حده بالبيع دون التكلفة يُعلَّم بتحذير لمن يرى التكلفة.
 */
export function PriceListsScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.catalog.pricesManage);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [lines, setLines] = useState<EditLine[]>([]);
  const [percent, setPercent] = useState(95);

  const lists = useQuery({ queryKey: ["catalog", "price-lists"], queryFn: catalogApi.priceLists });
  const current = selectedId ?? lists.data?.[0]?.id ?? null;
  const detail = useQuery({ queryKey: ["catalog", "price-list", current], queryFn: () => catalogApi.priceList(current!), enabled: !!current });

  useEffect(() => {
    if (detail.data) setLines(detail.data.lines);
  }, [detail.data]);

  const dirty = lines.filter((l) => l.dirty);
  const invalid = lines.filter((l) => !validMin(l));
  const showCost = lines.some((l) => l.standardCost !== null);

  const save = useAction({
    run: () => catalogApi.setMinPrices(current!, dirty.map((l) => ({ productId: l.productId, minPrice: l.minPrice }))),
    success: () => ["حُفظت الحدود الدنيا", "كل تغيير مسجل في سجل التدقيق."],
    failure: "تعذر الحفظ",
    invalidate: [["catalog"]],
  });
  useShortcut(Shortcuts.save, () => dirty.length > 0 && invalid.length === 0 && save.mutate(), { enabled: canManage });

  const edit = (productId: string, minPrice: number) =>
    setLines((ls) => ls.map((l) => (l.productId === productId ? withMin(l, minPrice) : l)));

  const applyPercent = () => {
    if (percent <= 0 || percent > 100) return;
    setLines((ls) => ls.map((l) => withMin(l, Math.max(1, Math.round((l.price * percent) / 100)))));
    toast.info(`الحد الأدنى = ${percent}% من سعر البيع لكل الأصناف`, "راجع ثم احفظ (Ctrl+S).");
  };

  const header = detail.data?.header;

  return (
    <section className="space-y-5">
      <PageHeader title="قوائم الأسعار" breadcrumb={["المنتجات والأسعار", "قوائم الأسعار"]} icon={<Tags className="size-5" />}
        subtitle="الأسعار من نظام الشركة؛ والحد الأدنى الذي لا يُباع دونه يُضبط هنا (BR-05)" />

      <div className="grid grid-cols-1 gap-5 xl:grid-cols-[300px_1fr]">
        {/* ===== القوائم ===== */}
        <div className="space-y-2">
          {lists.isPending && [0, 1, 2].map((k) => <Skeleton key={k} className="h-24 !rounded-xl" />)}
          {lists.data?.map((l, k) => (
            <button key={l.id} onClick={() => setSelectedId(l.id)} style={stagger(k)}
              className={`stagger lift block w-full rounded-xl p-4 text-start ring-1 ${current === l.id ? "bg-primary-soft ring-2 ring-primary" : "bg-surface ring-line"} ${l.isActive ? "" : "opacity-60"}`}>
              <div className="flex items-center justify-between gap-2">
                <b className="flex items-center gap-1.5">{l.isDefault && <Star className="size-4 fill-accent text-accent" aria-label="الافتراضية" />}{l.name}</b>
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

        {/* ===== الأصناف والحدود الدنيا ===== */}
        <Card padded={false} className="min-w-0">
          {!header ? (
            detail.isPending && current ? <div className="p-5"><Skeleton className="h-64" /></div> : <EmptyState icon={<Tags className="size-6" />} title="لا قوائم أسعار بعد" description="تصل القوائم من نظام الشركة بالمزامنة." />
          ) : (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line p-4">
                <div>
                  <h2 className="flex items-center gap-2 text-lg font-bold">{header.isDefault && <Star className="size-4 fill-accent text-accent" />}{header.name}</h2>
                  <p className="text-xs text-muted">سارية من {formatDate(header.validFrom)} {header.validTo ? `حتى ${formatDate(header.validTo)}` : "(مفتوحة)"} · {header.currency}</p>
                </div>
                <SyncInfo source={header.sourceSystem} syncedAtUtc={header.syncedAtUtc} />
              </div>
              <p className="flex items-center gap-2 border-b border-line bg-surface-alt/50 px-4 py-2 text-xs text-muted">
                <Info className="size-3.5 shrink-0" />تُدار القائمة وأسعار البيع في نظام الشركة، وتصل تغييراتها بالمزامنة.
              </p>

              {canManage && (
                <div className="flex flex-wrap items-center gap-2 border-b border-line px-4 py-2.5">
                  <Wand2 className="size-4 text-accent" />
                  <span className="text-sm">الحد الأدنى =</span>
                  <TextInput dir="ltr" type="number" min={1} max={100} step="0.5" className="!w-20" value={percent} onChange={(e) => setPercent(Number(e.target.value))} aria-label="نسبة الحد الأدنى من السعر" />
                  <span className="text-sm text-muted">% من سعر البيع</span>
                  <Button size="sm" onClick={applyPercent} disabled={percent <= 0 || percent > 100}>تطبيق على الكل</Button>
                  <div className="ms-auto flex items-center gap-2">
                    {dirty.length > 0 && <Button size="sm" variant="ghost" icon={<Undo2 className="size-3.5" />} onClick={() => setLines(detail.data!.lines)}>تراجع</Button>}
                    <Button size="sm" variant="primary" icon={<Save className="size-3.5" />} loading={save.isPending} disabled={dirty.length === 0 || invalid.length > 0} onClick={() => save.mutate()} title="Ctrl+S">
                      حفظ {dirty.length > 0 && <span className="animate-pop rounded-full bg-white/25 px-1.5">{dirty.length}</span>}
                    </Button>
                  </div>
                </div>
              )}
              {invalid.length > 0 && <p role="alert" className="animate-in bg-danger-soft px-4 py-2 text-xs font-semibold text-danger">{invalid.length} سطر: الحد الأدنى صفر أو أعلى من سعر البيع (BR-05). صحّحها قبل الحفظ.</p>}

              <div className="overflow-auto">
                <table className="w-full text-sm">
                  <thead className="bg-surface-alt text-xs text-muted">
                    <tr>
                      <th className="px-4 py-2.5 text-start font-medium">الصنف</th>
                      {showCost && <th className="px-3 py-2.5 text-start font-medium">التكلفة</th>}
                      <th className="px-3 py-2.5 text-start font-medium">سعر البيع</th>
                      <th className="px-3 py-2.5 text-start font-medium">الحد الأدنى</th>
                      {showCost && <th className="px-3 py-2.5 text-start font-medium">الهامش</th>}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {lines.map((l) => (
                      <tr key={l.productId} className={`transition-colors ${!validMin(l) ? "bg-danger-soft/60" : l.dirty ? "bg-warning-soft/40" : "hover:bg-surface-alt/60"}`}>
                        <td className="px-4 py-2">
                          <p className="font-semibold">{l.productName}</p>
                          <p className="text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{l.productCode}</span> · {l.category}</p>
                        </td>
                        {showCost && <td className="px-3 py-2 font-mono tabular-nums text-muted">{l.standardCost === null ? "—" : money(l.standardCost)}</td>}
                        <td className="px-3 py-2 font-mono font-semibold tabular-nums">{money(l.price)}</td>
                        <td className="px-3 py-2">
                          {canManage
                            ? <TextInput dir="ltr" type="number" min={1} max={l.price} value={l.minPrice} onChange={(e) => edit(l.productId, Number(e.target.value))} className="!w-28 !px-2 !py-1.5" aria-label={`الحد الأدنى ${l.productName}`} />
                            : <span className="font-mono tabular-nums">{money(l.minPrice)}</span>}
                          {l.belowCost && <span className="ms-1.5 inline-flex items-center gap-1 text-[11px] font-semibold text-danger" title="الحد الأدنى يسمح بالبيع بخسارة"><AlertTriangle className="size-3" />دون التكلفة</span>}
                        </td>
                        {showCost && <td className="px-3 py-2"><span className={`font-bold tabular-nums ${marginTone(l.marginPercent)}`}>{l.marginPercent ?? "—"}%</span></td>}
                      </tr>
                    ))}
                    {lines.length === 0 && <tr><td colSpan={5} className="p-8 text-center text-faint">لا أصناف في القائمة.</td></tr>}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </Card>
      </div>
    </section>
  );
}
