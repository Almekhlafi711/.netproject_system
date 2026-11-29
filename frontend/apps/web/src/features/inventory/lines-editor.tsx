import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Minus, Package, Plus, Search, Trash2 } from "lucide-react";
import { catalogApi } from "../catalog/catalog-api";
import { qty, type DocLine } from "./inventory-api";

export interface EditLine { productId: string; code: string; name: string; unit: string; quantity: number; available?: number }

/**
 * محرر أسطر المستند (طلب، تحويل، جرد) على طريقة أنظمة ERP: بحث عن الصنف وإضافته بنقرة،
 * ثم تعديل الكمية بالأزرار أو بالكتابة. يعرض المتاح في المصدر إن وُجد، ويُلوّن ما يتجاوزه.
 * في الجرد الأعمى لا يُمرَّر المتاح أصلاً.
 */
export function LinesEditor({
  lines, onChange, available, emptyText = "أضف أصنافاً من البحث أعلاه", restrictTo,
}: {
  lines: EditLine[];
  onChange: (lines: EditLine[]) => void;
  /** الرصيد المتاح لكل صنف في المصدر (اختياري). */
  available?: Record<string, number>;
  emptyText?: string;
  /** حصر الأصناف المتاحة للإضافة (مثل أصناف سيارة المندوب في الإرجاع). */
  restrictTo?: string[];
}) {
  const products = useQuery({ queryKey: ["catalog", "all-products"], queryFn: catalogApi.allProducts });
  const [search, setSearch] = useState("");

  const options = useMemo(() => {
    const term = search.trim();
    return (products.data?.items ?? [])
      .filter((p) => !lines.some((l) => l.productId === p.id))
      .filter((p) => !restrictTo || restrictTo.includes(p.id))
      .filter((p) => !term || p.name.includes(term) || p.code.includes(term.toUpperCase()))
      .slice(0, 8);
  }, [products.data, lines, search, restrictTo]);

  const set = (id: string, q: number) => onChange(lines.map((l) => (l.productId === id ? { ...l, quantity: Math.max(0, q) } : l)));

  return (
    <div className="space-y-3">
      <div className="relative">
        <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-faint" />
        <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="ابحث عن صنف بالاسم أو الرمز لإضافته…"
          className="w-full rounded-xl border border-line bg-surface py-2.5 pe-3 ps-9 text-sm outline-none focus:border-primary focus:ring-3 focus:ring-primary/15" />
        {search.trim() && (
          <ul className="animate-scale-in absolute inset-x-0 top-full z-10 mt-1 max-h-64 overflow-auto rounded-xl bg-surface p-1 shadow-pop ring-1 ring-line">
            {options.length === 0 && <li className="p-3 text-center text-sm text-faint">لا نتائج</li>}
            {options.map((p) => (
              <li key={p.id}>
                <button type="button" onClick={() => { onChange([...lines, { productId: p.id, code: p.code, name: p.name, unit: p.unit, quantity: 1, available: available?.[p.id] }]); setSearch(""); }}
                  className="flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start hover:bg-surface-alt">
                  <Package className="size-4 text-faint" />
                  <span className="flex-1 text-sm">{p.name} <span dir="ltr" className="whitespace-nowrap font-mono text-xs text-faint">{p.code}</span></span>
                  {available && <span className="text-xs text-muted">متاح {qty(available[p.id] ?? 0)}</span>}
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>

      <div className="overflow-hidden rounded-xl ring-1 ring-line">
        <table className="w-full text-sm">
          <thead className="bg-surface-alt text-xs text-muted">
            <tr>
              <th className="px-3 py-2 text-start font-medium">الصنف</th>
              {available && <th className="px-3 py-2 text-start font-medium">المتاح</th>}
              <th className="px-3 py-2 text-start font-medium">الكمية</th>
              <th className="w-10" />
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {lines.length === 0 && <tr><td colSpan={4} className="p-6 text-center text-faint">{emptyText}</td></tr>}
            {lines.map((l) => {
              const over = available && l.quantity > (available[l.productId] ?? 0);
              return (
                <tr key={l.productId} className={`animate-in ${over ? "bg-danger-soft/50" : ""}`}>
                  <td className="px-3 py-2">
                    <p className="font-medium">{l.name}</p>
                    <p className="text-[11px] text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{l.code}</span> · {l.unit}</p>
                  </td>
                  {available && <td className={`px-3 py-2 font-mono tabular-nums ${over ? "font-bold text-danger" : "text-muted"}`}>{qty(available[l.productId] ?? 0)}</td>}
                  <td className="px-3 py-2">
                    <div className="inline-flex items-center rounded-lg ring-1 ring-line">
                      <button type="button" onClick={() => set(l.productId, l.quantity - 1)} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="إنقاص"><Minus className="size-3.5" /></button>
                      <input dir="ltr" lang="en" inputMode="decimal" value={l.quantity} onFocus={(e) => e.target.select()}
                        onChange={(e) => set(l.productId, Number(e.target.value.replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d))).replace(/[^\d.]/g, "")) || 0)}
                        className="w-16 border-x border-line bg-transparent py-1 text-center font-mono tabular-nums outline-none" aria-label={`كمية ${l.name}`} />
                      <button type="button" onClick={() => set(l.productId, l.quantity + 1)} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="زيادة"><Plus className="size-3.5" /></button>
                    </div>
                  </td>
                  <td className="px-2">
                    <button type="button" onClick={() => onChange(lines.filter((x) => x.productId !== l.productId))} className="rounded p-1 text-faint hover:bg-danger-soft hover:text-danger" aria-label="حذف"><Trash2 className="size-4" /></button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}

/** عرض أسطر مستند للقراءة: المرسل والمستلم والفرق، أو العدد والنظام والفرق في الجرد. */
export function DocLinesTable({ lines, mode }: { lines: DocLine[]; mode: "request" | "transfer" | "count" }) {
  // في الجرد المكشوف: الفروق أولاً، والأسطر المطابقة تُطوى (المراجع يهمه الفرق لا التطابق)
  const [all, setAll] = useState(false);
  const known = mode === "count" && lines.some((l) => l.difference != null);
  const sorted = known ? [...lines].sort((a, b) => Math.abs(b.difference ?? 0) - Math.abs(a.difference ?? 0)) : lines;
  const matching = known ? lines.filter((l) => !l.difference).length : 0;
  const shown = known && !all && matching > 2 && matching < lines.length ? sorted.filter((l) => l.difference) : sorted;
  return (
    <div className="overflow-hidden rounded-xl ring-1 ring-line">
      <table className="w-full text-sm">
        <thead className="bg-surface-alt text-xs text-muted">
          <tr>
            <th className="px-3 py-2 text-start font-medium">الصنف</th>
            {mode === "count" && <th className="px-3 py-2 text-start font-medium">رصيد النظام</th>}
            <th className="px-3 py-2 text-start font-medium">{mode === "count" ? "المعدود" : mode === "transfer" ? "المرسل" : "المطلوب"}</th>
            {mode === "transfer" && <th className="px-3 py-2 text-start font-medium">المستلم</th>}
            {mode !== "request" && <th className="px-3 py-2 text-start font-medium">الفرق</th>}
          </tr>
        </thead>
        <tbody className="divide-y divide-line">
          {shown.map((l) => {
            const diff = mode === "count" ? l.difference : l.received != null ? l.received - l.quantity : null;
            return (
              <tr key={l.productId}>
                <td className="px-3 py-2"><p className="font-medium">{l.productName}</p><p dir="ltr" className="text-end font-mono text-[11px] text-faint">{l.productCode}</p></td>
                {mode === "count" && <td className="px-3 py-2 font-mono tabular-nums text-muted">{l.systemQuantity == null ? "🔒" : qty(l.systemQuantity)}</td>}
                <td className="px-3 py-2 font-mono tabular-nums">{qty(l.quantity)}</td>
                {mode === "transfer" && <td className="px-3 py-2 font-mono tabular-nums">{qty(l.received)}</td>}
                {mode !== "request" && (
                  <td className={`px-3 py-2 font-mono font-bold tabular-nums ${diff == null || diff === 0 ? "text-faint" : diff < 0 ? "text-danger" : "text-success"}`}>
                    {diff == null ? "—" : diff > 0 ? `\u200E+${qty(diff)}` : qty(diff)}
                  </td>
                )}
              </tr>
            );
          })}
        </tbody>
      </table>
      {shown.length < sorted.length && (
        <button type="button" onClick={() => setAll(true)} className="w-full border-t border-line bg-surface-alt/60 py-2 text-xs font-medium text-primary hover:bg-surface-alt">
          {matching} صنف مطابق — عرض الكل
        </button>
      )}
    </div>
  );
}
