import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  AlertTriangle, BadgePercent, CheckCircle2, CircleDollarSign, FileText, Hourglass, Minus, Navigation, Package, Plus, ReceiptText, Search, ShieldAlert,
  ShoppingCart, Store, Trash2, Truck, Wallet, X,
} from "lucide-react";
import { SummaryList } from "../../components/ui/detail";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, TextInput } from "../../components/ui/fields";
import { CountUp, Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { useWorkspace } from "../../workspace/workspace";
import { fmtTime } from "../../lib/format";
import { segmentOf, type Segment } from "../customers/customers-api";
import { useCollect, useOpenInvoice, useOpenStatement } from "./sales-nav";
import {
  money, sum, newDocumentId, newIdempotencyKey, pct, qty, reasonsOf, salesApi, type InvoiceQuote, type InvoiceResult, type MySalesDay, type PaymentType, type QuoteLine, type SaleLine,
  type SellCatalog, type SellItem,
} from "./sales-api";

function useDebounced<T>(value: T, ms: number) {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(id);
  }, [value, ms]);
  return debounced;
}

/**
 * نقطة البيع الميدانية (UC-10) على طريقة تطبيقات Van Sales العالمية (SAP DSD، Salesforce Consumer Goods):
 * سياق الزيارة والعميل وحالته الائتمانية ← كتالوج بأرصدة السيارة وخصوماتها ← سلة تُسعَّر لحظياً بمحرك الخادم نفسه
 * ← ترحيل برقم رسمي، أو إرسال للاعتماد إن تجاوز الحد الائتماني أو صلاحية الخصم.
 */
export function PosScreen() {
  const day = useQuery({ queryKey: ["sales", "my-day"], queryFn: salesApi.myDay, refetchInterval: 30_000 });
  const { open } = useWorkspace();

  if (day.isPending) return <div className="space-y-4"><Skeleton className="h-28 !rounded-2xl" /><div className="grid grid-cols-1 gap-4 lg:grid-cols-[1fr_400px]"><Skeleton className="h-96 !rounded-xl" /><Skeleton className="h-96 !rounded-xl" /></div></div>;
  const d = day.data;

  return (
    <section className="space-y-4">
      {d && <TodayStrip day={d} />}
      {d?.visitCustomerId
        ? <PosBoard key={d.visitCustomerId} customerId={d.visitCustomerId} />
        : (
          <Card>
            <EmptyState icon={<Store className="size-6" />} title={d?.hasOpenTrip ? "لا توجد زيارة مفتوحة" : "رحلتك لم تبدأ بعد"}
              description="البيع يتم داخل زيارة مفتوحة للعميل (BR-10). سجّل وصولك عند العميل من «رحلتي اليوم» ثم عد هنا." />
            <div className="flex justify-center pb-6">
              <Button variant="primary" icon={<Navigation className="size-4" />} onClick={() => open({ key: "field.my", screen: "field.my", title: "رحلتي اليوم" })}>رحلتي اليوم</Button>
            </div>
          </Card>
        )}
    </section>
  );
}

function TodayStrip({ day }: { day: MySalesDay }) {
  const items = [
    { label: "مبيعات اليوم", value: sum(day.sales), sub: `${day.invoices} فاتورة`, icon: ShoppingCart, tone: "var(--sr-section-sales)" },
    { label: "نقدي / آجل", value: `${sum(day.cashSales)} / ${sum(day.creditSales)}`, sub: "ر.ي", icon: CircleDollarSign, tone: "var(--sr-info)" },
    { label: "التحصيل", value: sum(day.collected), sub: "سندات اليوم", icon: ReceiptText, tone: "var(--sr-success)" },
    { label: "نقدية العهدة", value: sum(day.cashInHand), sub: "تُطابق في الإغلاق", icon: Wallet, tone: "var(--sr-accent)" },
    { label: "بانتظار الاعتماد", value: String(day.pending), sub: "فواتير معلّقة", icon: Hourglass, tone: "var(--sr-warning)" },
  ];
  return (
    // على الهاتف صف واحد يُمرَّر أفقياً (البيع هو المهم لا المؤشرات)، وعلى الشاشات الأوسع خمسة أعمدة
    <div className="scrollbar-none -mx-1 flex snap-x gap-3 overflow-x-auto px-1 pb-1 md:mx-0 md:grid md:grid-cols-5 md:overflow-visible md:px-0 md:pb-0">
      {items.map((x, i) => (
        <div key={x.label} style={stagger(i)} className="stagger flex min-w-[150px] shrink-0 snap-start items-center gap-3 rounded-xl bg-surface p-3 shadow-card ring-1 ring-line md:min-w-0">
          <span className="grid size-9 shrink-0 place-items-center rounded-lg" style={{ background: `color-mix(in oklab, ${x.tone} 14%, transparent)`, color: x.tone }}><x.icon className="size-4" /></span>
          <div className="min-w-0">
            <p className="truncate text-[11px] text-muted">{x.label}</p>
            <p className="truncate font-bold tabular-nums">{x.value}</p>
            <p className="truncate text-[10px] text-faint">{x.sub}</p>
          </div>
        </div>
      ))}
    </div>
  );
}

function PosBoard({ customerId }: { customerId: string }) {
  const catalog = useQuery({ queryKey: ["sales", "catalog", customerId], queryFn: () => salesApi.sellCatalog(customerId) });
  const [lines, setLines] = useState<SaleLine[]>([]);
  const [payment, setPayment] = useState<PaymentType>("Cash");
  const [notes, setNotes] = useState("");
  const [result, setResult] = useState<InvoiceResult | null>(null);

  const signature = JSON.stringify([payment, lines]);
  const debounced = useDebounced(lines, 250);
  const quote = useQuery({
    queryKey: ["sales", "quote", customerId, payment, JSON.stringify(debounced)],
    queryFn: () => salesApi.quote(customerId, payment, debounced),
    enabled: debounced.length > 0,
    placeholderData: keepPreviousData,
  });
  // هوية الفاتورة ثابتة حتى تنجح أو تُبدأ سلة جديدة (F7.1)، ومفتاح الطلب لكل محتوى: إعادة الإرسال بعد انقطاع الشبكة
  // تعيد الفاتورة نفسها ولا تكررها، وإن تغيّر المحتوى بعد إرسال غامض رفضه الخادم ولم يُنشئ فاتورة ثانية (NFR-12)
  const [documentId, setDocumentId] = useState(newDocumentId);
  const idempotencyKey = useMemo(() => newIdempotencyKey(), [signature, notes, documentId]); // eslint-disable-line react-hooks/exhaustive-deps

  const post = useAction({
    run: () => salesApi.createInvoice({ documentId, customerId, paymentType: payment, lines, notes: notes || null }, idempotencyKey),
    failure: "تعذر ترحيل الفاتورة",
    invalidate: [["sales"], ["inventory"]],
    onSuccess: (r) => {
      setResult(r);
      setDocumentId(newDocumentId());
      if (r.status === "Posted") toast.success(`رُحّلت الفاتورة ${r.number}`, "خُصمت الكميات من سيارتك وقُيدت على العميل.");
      else toast.info("أُرسلت الفاتورة للاعتماد", "ستتحول إلى مرحّلة فور اعتماد المشرف.");
    },
  });

  const set = (productId: string, patch: Partial<SaleLine>) =>
    setLines((ls) => ls.map((l) => (l.productId === productId ? { ...l, ...patch } : l)).filter((l) => l.quantity > 0));
  const add = (item: SellItem, by = 1) =>
    setLines((ls) => (ls.some((l) => l.productId === item.productId)
      ? ls.map((l) => (l.productId === item.productId ? { ...l, quantity: Math.min(item.vanQuantity, l.quantity + by) } : l))
      : [...ls, { productId: item.productId, quantity: Math.min(item.vanQuantity, by), discountPercent: 0 }]));
  const reset = () => { setLines([]); setNotes(""); setResult(null); setPayment("Cash"); setDocumentId(newDocumentId()); };

  if (catalog.isPending) return <div className="grid grid-cols-1 gap-4 lg:grid-cols-[1fr_400px]"><Skeleton className="h-96 !rounded-xl" /><Skeleton className="h-96 !rounded-xl" /></div>;
  if (!catalog.data) return null;
  const c = catalog.data;

  return (
    <div className="space-y-4">
      <VisitHeader catalog={c} />
      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(340px,420px)]">
        <ProductGrid catalog={c} lines={lines} onAdd={add} />
        <div className="lg:sticky lg:top-2">
          {result
            ? <ResultPanel result={result} customerId={customerId} customerName={c.customer.name} onNew={reset} onEdit={() => setResult(null)} />
            : (
              <CartPanel catalog={c} lines={lines} payment={payment} onPayment={setPayment} quoteLines={quote.data?.lines ?? []} quote={lines.length ? quote.data : undefined}
                quoting={quote.isFetching} onSet={set} notes={notes} onNotes={setNotes} posting={post.isPending} onPost={() => post.mutate()} onClear={() => setLines([])} />
            )}
        </div>
      </div>
    </div>
  );
}

function VisitHeader({ catalog }: { catalog: SellCatalog }) {
  const c = catalog.customer;
  const openStatement = useOpenStatement();
  const collect = useCollect();
  const seg = segmentOf(c.segment as Segment);
  const used = c.creditLimit > 0 ? Math.min(100, (c.balance / c.creditLimit) * 100) : 0;
  return (
    <div className="hero-panel animate-in relative overflow-hidden rounded-2xl p-5 text-white shadow-card" style={{ background: "linear-gradient(135deg, var(--sr-section-sales), color-mix(in oklab, var(--sr-section-sales) 50%, #0f172a))" }}>
      <Store className="absolute -bottom-8 -start-6 size-44 opacity-10" />
      <div className="relative flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2 text-xs">
            <span className="rounded-full bg-white/15 px-2 py-0.5">زيارة مفتوحة {catalog.visitStartedAtUtc && `منذ ${fmtTime(catalog.visitStartedAtUtc)}`}</span>
            <span className="rounded-full bg-white/15 px-2 py-0.5">{seg.label}</span>
            {c.priceListName && <span className="rounded-full bg-white/15 px-2 py-0.5">{c.priceListName}</span>}
          </div>
          <h2 className="mt-2 text-2xl font-bold">{c.name}</h2>
          <p className="text-sm opacity-80"><span dir="ltr" className="whitespace-nowrap font-mono">{c.code}</span>{c.address && ` · ${c.address}`}{c.phone && <> · <span dir="ltr">{c.phone}</span></>}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button size="sm" className="!bg-white/15 !text-white !ring-white/25 hover:!bg-white/25" icon={<FileText className="size-4" />} onClick={() => openStatement({ id: c.id, name: c.name })}>كشف الحساب</Button>
          {c.balance > 0 && <Button size="sm" className="!bg-white/15 !text-white !ring-white/25 hover:!bg-white/25" icon={<ReceiptText className="size-4" />} onClick={() => collect({ customerId: c.id, customerName: c.name })}>تحصيل</Button>}
        </div>
      </div>
      <div className="relative mt-4 grid grid-cols-1 gap-3 text-sm sm:grid-cols-4">
        <Meter label="الحد الائتماني" value={sum(c.creditLimit)} />
        <Meter label="الذمة الحالية" value={sum(c.balance)} />
        <Meter label="المتاح للآجل" value={sum(c.available)} />
        <Meter label="متأخر السداد" value={sum(c.overdue)} alert={c.overdue > 0} />
      </div>
      {c.creditLimit > 0 && (
        <div className="relative mt-3 h-1.5 overflow-hidden rounded-full bg-white/15">
          <div className={`h-full rounded-full transition-all ${used > 90 ? "bg-danger" : used > 70 ? "bg-warning" : "bg-primary"}`} style={{ width: `${used}%` }} />
        </div>
      )}
    </div>
  );
}

function Meter({ label, value, alert }: { label: string; value: string; alert?: boolean }) {
  return (
    <div className={`rounded-lg px-3 py-2 ${alert ? "bg-danger-soft text-danger ring-1 ring-danger/30" : "bg-white/5"}`}>
      <p className="text-[11px] opacity-75">{label}</p>
      <p className="font-bold tabular-nums">{value} <span className="text-[10px] font-normal opacity-70">ر.ي</span></p>
    </div>
  );
}

function ProductGrid({ catalog, lines, onAdd }: { catalog: SellCatalog; lines: SaleLine[]; onAdd: (item: SellItem, by?: number) => void }) {
  const [search, setSearch] = useState("");
  const [category, setCategory] = useState<string | null>(null);
  const categories = useMemo(() => [...new Set(catalog.items.map((i) => i.category))], [catalog.items]);
  const inCart = Object.fromEntries(lines.map((l) => [l.productId, l.quantity]));
  const items = catalog.items.filter((i) => (!category || i.category === category) && (!search.trim() || i.name.includes(search.trim()) || i.code.includes(search.trim().toUpperCase())));

  return (
    <Card padded={false} className="overflow-hidden">
      <div className="space-y-3 border-b border-line p-4">
        <div className="relative">
          <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-faint" />
          <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="ابحث بالاسم أو الرمز…" aria-label="بحث في الأصناف"
            className="w-full rounded-xl border border-line bg-surface-alt/60 py-2.5 pe-3 ps-9 text-sm outline-none focus:border-primary focus:bg-surface focus:ring-3 focus:ring-primary/15" />
        </div>
        <div className="flex gap-1.5 overflow-x-auto pb-1">
          {[null, ...categories].map((cat) => (
            <button key={cat ?? "all"} onClick={() => setCategory(cat)}
              className={`shrink-0 rounded-full px-3 py-1 text-xs font-medium transition ${category === cat ? "bg-primary text-white" : "bg-surface-alt text-muted hover:text-fg"}`}>
              {cat ?? `الكل (${catalog.items.length})`}
            </button>
          ))}
        </div>
      </div>
      <div className="grid max-h-[calc(100vh-330px)] min-h-72 grid-cols-2 gap-2.5 overflow-auto p-4 md:grid-cols-3 2xl:grid-cols-4">
        {items.map((item, i) => {
          const count = inCart[item.productId] ?? 0;
          const empty = item.vanQuantity <= 0;
          const rule = item.rules[0];
          return (
            <button key={item.productId} disabled={empty} onClick={() => onAdd(item)} style={stagger(Math.min(i, 12))}
              className={`stagger group relative flex flex-col rounded-xl p-3 text-start ring-1 transition ${count ? "bg-primary-soft/60 ring-primary" : "bg-surface ring-line hover:-translate-y-0.5 hover:ring-primary/50 hover:shadow-card"} disabled:cursor-not-allowed disabled:opacity-45 disabled:hover:translate-y-0`}>
              <div className="mb-1.5 flex items-center justify-between gap-1">
                <span className="truncate text-[10px] text-faint">{item.category}</span>
                <span className={`inline-flex items-center gap-1 rounded-full px-1.5 py-0.5 text-[10px] font-bold tabular-nums ${empty ? "bg-danger-soft text-danger" : item.vanQuantity < 3 ? "bg-warning-soft text-warning" : "bg-surface-alt text-muted"}`}>
                  <Truck className="size-3" />{qty(item.vanQuantity)}
                </span>
              </div>
              <p className="line-clamp-2 min-h-10 text-sm font-semibold leading-5">{item.name}</p>
              <p dir="ltr" className="text-end font-mono text-[10px] text-faint">{item.code}</p>
              <div className="mt-auto flex items-end justify-between pt-2">
                <p className="text-base font-bold tabular-nums">{money(item.price)}<span className="ms-1 text-[10px] font-normal text-muted">/{item.unit}</span></p>
              </div>
              {rule && <p className="mt-1 inline-flex w-fit items-center gap-1 rounded-md bg-success-soft px-1.5 py-0.5 text-[10px] font-semibold text-success"><BadgePercent className="size-3" />{pct(rule.percent)} من {qty(rule.minQuantity)}</p>}
              {count > 0 && <span className="animate-pop absolute -end-1.5 -top-1.5 grid size-6 place-items-center rounded-full bg-primary text-xs font-bold text-white shadow tabular-nums">{qty(count)}</span>}
            </button>
          );
        })}
        {items.length === 0 && <p className="col-span-full py-10 text-center text-sm text-faint">لا أصناف مطابقة</p>}
      </div>
    </Card>
  );
}

function CartPanel({
  catalog, lines, payment, onPayment, quote, quoteLines, quoting, onSet, notes, onNotes, posting, onPost, onClear,
}: {
  catalog: SellCatalog; lines: SaleLine[]; payment: PaymentType; onPayment: (p: PaymentType) => void; quote: InvoiceQuote | undefined; quoteLines: QuoteLine[];
  quoting: boolean; onSet: (id: string, patch: Partial<SaleLine>) => void; notes: string; onNotes: (v: string) => void; posting: boolean; onPost: () => void; onClear: () => void;
}) {
  const items = Object.fromEntries(catalog.items.map((i) => [i.productId, i]));
  const byId = Object.fromEntries(quoteLines.map((l) => [l.productId, l]));
  const c = catalog.customer;
  const creditAllowed = c.creditLimit > 0 && c.paymentTermDays > 0 && !c.creditHold;
  const blocked = (quote?.blocking.length ?? 0) > 0;

  return (
    <Card padded={false} className="flex max-h-[calc(100vh-150px)] flex-col overflow-hidden">
      <div className="flex items-center justify-between border-b border-line px-4 py-3">
        <h3 className="flex items-center gap-2 font-bold"><ShoppingCart className="size-4 text-primary" />السلة {lines.length > 0 && <Badge tone="blue">{lines.length}</Badge>}</h3>
        {lines.length > 0 && <button onClick={onClear} className="text-xs text-muted hover:text-danger">تفريغ</button>}
      </div>

      <div className="grid grid-cols-2 gap-1 p-3" role="radiogroup" aria-label="طريقة الدفع">
        {(["Cash", "Credit"] as PaymentType[]).map((p) => (
          <button key={p} role="radio" aria-checked={payment === p} disabled={p === "Credit" && !creditAllowed} onClick={() => onPayment(p)}
            className={`rounded-lg py-2 text-sm font-semibold transition ${payment === p ? "bg-primary text-white shadow-sm" : "bg-surface-alt text-muted hover:text-fg"} disabled:cursor-not-allowed disabled:opacity-40`}
            title={p === "Credit" && !creditAllowed ? (c.creditHold ? `البيع الآجل مجمَّد: ${c.creditHoldReason ?? "بقرار معتمد"}` : "العميل نقدي فقط (لا حد ائتماني أو أجل)") : undefined}>
            {p === "Cash" ? "نقدي" : `آجل ${c.paymentTermDays} يوماً`}
          </button>
        ))}
      </div>
      {c.creditHold && (
        <p className="mx-3 mb-2 rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning">البيع الآجل مجمَّد لهذا العميل بقرار معتمد{c.creditHoldReason && `: ${c.creditHoldReason}`} — البيع نقداً فقط.</p>
      )}

      <div className="min-h-0 flex-1 overflow-auto px-3">
        {lines.length === 0 && (
          <div className="grid place-items-center py-12 text-center text-sm text-faint">
            <Package className="mb-2 size-8" />
            اضغط على الأصناف لإضافتها
          </div>
        )}
        <ul className="space-y-2 pb-3">
          {lines.map((l) => {
            const item = items[l.productId];
            const q = byId[l.productId];
            if (!item) return null;
            return (
              <li key={l.productId} className={`animate-in rounded-xl p-3 ring-1 ${q?.shortage || q?.belowMinPrice ? "bg-danger-soft/40 ring-danger/40" : q?.exceedsDiscount ? "bg-warning-soft/50 ring-warning/40" : "ring-line"}`}>
                <div className="flex items-start gap-2">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold">{item.name}</p>
                    <p className="text-[11px] text-muted tabular-nums">{money(item.price)} × {qty(l.quantity)} {item.unit} · متاح {qty(item.vanQuantity)}</p>
                  </div>
                  <p className="text-sm font-bold tabular-nums">{q ? money(q.lineTotal) : "…"}</p>
                </div>
                <div className="mt-2 flex items-center gap-2">
                  <div className="inline-flex items-center rounded-lg bg-surface ring-1 ring-line">
                    <button onClick={() => onSet(l.productId, { quantity: l.quantity - 1 })} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="إنقاص"><Minus className="size-3.5" /></button>
                    <TextInput type="number" min={0} max={item.vanQuantity} value={l.quantity} onChange={(e) => onSet(l.productId, { quantity: Math.min(item.vanQuantity, Number(e.target.value) || 0) })}
                      className="!h-8 !w-14 !rounded-none !border-0 !border-x !border-line !px-1 text-center" aria-label={`كمية ${item.name}`} />
                    <button onClick={() => onSet(l.productId, { quantity: Math.min(item.vanQuantity, l.quantity + 1) })} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="زيادة"><Plus className="size-3.5" /></button>
                  </div>
                  <div className="flex items-center gap-1" title={`خصمك المسموح دون اعتماد ${pct(catalog.repMaxDiscount)}، والحد الأقصى بسبب الحد الأدنى للسعر ${pct(item.maxDiscountPercent)}`}>
                    <BadgePercent className="size-3.5 text-faint" />
                    <TextInput type="number" min={0} max={100} step="0.5" value={l.discountPercent} onChange={(e) => onSet(l.productId, { discountPercent: Math.max(0, Math.min(100, Number(e.target.value) || 0)) })}
                      className="!h-8 !w-16 !px-2 text-center" aria-label={`خصم ${item.name}`} />
                  </div>
                  <button onClick={() => onSet(l.productId, { quantity: 0 })} className="ms-auto rounded p-1.5 text-faint hover:bg-danger-soft hover:text-danger" aria-label="حذف"><Trash2 className="size-4" /></button>
                </div>
                {q && (q.autoDiscountPercent > 0 || q.shortage || q.belowMinPrice || q.exceedsDiscount) && (
                  <div className="mt-2 flex flex-wrap gap-1.5 text-[11px]">
                    {q.autoDiscountPercent > 0 && <span className="rounded-md bg-success-soft px-1.5 py-0.5 font-semibold text-success">خصم كمي {pct(q.autoDiscountPercent)} · {q.autoRuleName}</span>}
                    {q.shortage && <span className="rounded-md bg-danger-soft px-1.5 py-0.5 font-semibold text-danger">رصيد السيارة {qty(q.available)} فقط</span>}
                    {q.belowMinPrice && <span className="rounded-md bg-danger-soft px-1.5 py-0.5 font-semibold text-danger">دون الحد الأدنى {money(q.minPrice)} (BR-05)</span>}
                    {q.exceedsDiscount && !q.belowMinPrice && <span className="rounded-md bg-warning-soft px-1.5 py-0.5 font-semibold text-warning">يتجاوز صلاحيتك {pct(catalog.repMaxDiscount)} ← اعتماد</span>}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      </div>

      {lines.length > 0 && (
        <div className="space-y-3 border-t border-line bg-surface-alt/40 p-4">
          <SummaryList className={`transition-opacity ${quoting ? "opacity-60" : ""}`} rows={[
            { label: "الإجمالي قبل الخصم", value: money(quote?.gross) },
            { label: "الخصومات", value: quote?.discount ? `\u200E− ${money(quote.discount)}` : "0", tone: "success" },
            { label: "الضريبة", value: money(quote?.tax) },
            {
              label: "الصافي المستحق", total: true,
              value: <span className="text-2xl font-black">{quote ? <CountUp value={Math.round(quote.total)} /> : "…"} <span className="text-xs font-normal text-muted">ر.ي</span></span>,
            },
          ]} />

          {payment === "Credit" && quote && <CreditGauge limit={quote.creditLimit} before={quote.openBalance} after={quote.balanceAfter} />}

          {blocked && (
            <div className="space-y-1 rounded-lg bg-danger-soft px-3 py-2 text-xs text-danger">
              {quote!.blocking.map((b) => <p key={b} className="flex gap-1.5"><X className="mt-0.5 size-3 shrink-0" />{b}</p>)}
            </div>
          )}
          {!blocked && quote?.requiresApproval && (
            <div className="flex gap-2 rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning">
              <ShieldAlert className="mt-0.5 size-4 shrink-0" />
              <div>
                <p className="font-bold">ستُرسل للاعتماد قبل الترحيل (BR-06)</p>
                {quote.exceedsCredit && <p>تتجاوز الحد الائتماني بـ {money(quote.balanceAfter - quote.creditLimit)} ر.ي</p>}
                {quote.exceedsDiscount && <p>خصم يدوي أعلى من صلاحيتك ({pct(catalog.repMaxDiscount)})</p>}
              </div>
            </div>
          )}

          <input value={notes} onChange={(e) => onNotes(e.target.value)} maxLength={500} placeholder="ملاحظة على الفاتورة (اختياري)"
            className="w-full rounded-lg border border-line bg-surface px-3 py-2 text-sm outline-none focus:border-primary" />

          <Button variant="primary" className="h-12 w-full text-base" loading={posting} disabled={blocked || !quote || quoting}
            icon={quote?.requiresApproval ? <Hourglass className="size-5" /> : <CheckCircle2 className="size-5" />} onClick={onPost}>
            {quote?.requiresApproval ? "إرسال للاعتماد" : "ترحيل الفاتورة"}{quote && ` · ${money(quote.total)}`}
          </Button>
        </div>
      )}
    </Card>
  );
}

/** مقياس الائتمان: الذمة الحالية + هذه الفاتورة مقابل الحد. */
function CreditGauge({ limit, before, after }: { limit: number; before: number; after: number }) {
  const max = Math.max(limit, after, 1);
  const over = after > limit;
  return (
    <div className="rounded-lg bg-surface p-3 ring-1 ring-line">
      <div className="mb-1.5 flex justify-between text-[11px] text-muted">
        <span>الذمة بعد الفاتورة</span>
        <span className={`font-bold tabular-nums ${over ? "text-danger" : "text-fg"}`}>{money(after)} / {money(limit)}</span>
      </div>
      <div className="relative h-2.5 overflow-hidden rounded-full bg-surface-alt">
        <div className="absolute inset-y-0 start-0 bg-primary/70" style={{ width: `${(Math.max(0, before) / max) * 100}%` }} />
        <div className={`absolute inset-y-0 ${over ? "bg-danger" : "bg-accent"}`} style={{ insetInlineStart: `${(Math.max(0, before) / max) * 100}%`, width: `${(Math.max(0, after - before) / max) * 100}%` }} />
        {limit < max && <div className="absolute inset-y-0 w-0.5 bg-fg" style={{ insetInlineStart: `${(limit / max) * 100}%` }} />}
      </div>
    </div>
  );
}

function ResultPanel({ result, customerId, customerName, onNew, onEdit }: { result: InvoiceResult; customerId: string; customerName: string; onNew: () => void; onEdit: () => void }) {
  const openInvoice = useOpenInvoice();
  const collect = useCollect();
  const queryClient = useQueryClient();
  // الفاتورة المعلّقة: نتابع قرار المعتمِد كل بضع ثوانٍ بينما المندوب عند العميل
  const live = useQuery({
    queryKey: ["sales", "invoice", result.id],
    queryFn: () => salesApi.invoice(result.id),
    refetchInterval: (q) => (q.state.data?.status === "PendingApproval" || (!q.state.data && result.status === "PendingApproval") ? 4000 : false),
  });
  const status = live.data?.status ?? result.status;
  const number = live.data?.number ?? result.number;
  const reasons = reasonsOf(live.data?.approvalReasons ?? result.reasons);

  useEffect(() => {
    if (status === "Posted" && result.status === "PendingApproval") {
      toast.success(`اعتُمدت الفاتورة ${number}`, "رُحّلت وخُصمت الكميات من سيارتك.");
      void queryClient.invalidateQueries({ queryKey: ["sales", "my-day"] });
    }
  }, [status]); // eslint-disable-line react-hooks/exhaustive-deps

  const cancel = useAction({
    run: () => salesApi.cancelInvoice(result.id),
    success: "أُلغي الطلب",
    failure: "تعذر الإلغاء",
    onSuccess: () => { onEdit(); },
  });

  if (status === "PendingApproval" || status === "Rejected") {
    const rejected = status === "Rejected";
    return (
      <Card className="animate-pop text-center">
        <span className={`mx-auto grid size-16 place-items-center rounded-full ${rejected ? "bg-danger-soft text-danger" : "bg-warning-soft text-warning"}`}>
          {rejected ? <X className="size-8" /> : <Hourglass className="size-8 animate-pulse" />}
        </span>
        <h3 className="mt-3 text-lg font-bold">{rejected ? "رُفض طلب الاعتماد" : "بانتظار اعتماد المشرف"}</h3>
        <p className="mt-1 text-sm text-muted">{rejected ? `«${live.data?.decisionNote ?? ""}» — ${live.data?.decidedByName ?? ""}` : "لا رقم ولا أثر على المخزون حتى القرار. الشاشة تتحدث تلقائياً."}</p>
        {!rejected && (
          <div className="mt-3 flex justify-center gap-2 text-xs">
            {reasons.credit && <Badge tone="amber">تجاوز الحد الائتماني</Badge>}
            {reasons.discount && <Badge tone="amber">خصم أعلى من الصلاحية</Badge>}
          </div>
        )}
        <div className="mt-5 grid gap-2">
          {rejected
            ? <Button variant="primary" onClick={onEdit}>تعديل السلة وإعادة المحاولة</Button>
            : <Button variant="danger" loading={cancel.isPending} onClick={() => cancel.mutate()}>إلغاء الطلب وتعديل السلة</Button>}
          <Button variant="ghost" onClick={onNew}>فاتورة جديدة</Button>
        </div>
      </Card>
    );
  }

  return (
    <Card className="animate-pop text-center">
      <span className="mx-auto grid size-16 place-items-center rounded-full bg-success-soft text-success"><CheckCircle2 className="size-9" /></span>
      <h3 className="mt-3 text-lg font-bold">رُحّلت الفاتورة</h3>
      <p dir="ltr" className="mt-1 font-mono text-lg font-bold text-primary">{number}</p>
      {live.data && <p className="mt-1 text-sm text-muted">{money(live.data.total)} ر.ي · {live.data.paymentType === "Cash" ? "مسددة نقداً" : `آجلة حتى ${live.data.dueDate}`}</p>}
      <div className="mt-5 grid gap-2">
        <Button variant="primary" icon={<FileText className="size-4" />} onClick={() => openInvoice({ id: result.id, number })}>عرض الفاتورة وطباعتها</Button>
        {live.data?.paymentType === "Credit" && <Button icon={<ReceiptText className="size-4" />} onClick={() => collect({ customerId, customerName, invoiceId: result.id })}>تحصيل دفعة الآن</Button>}
        <Button variant="ghost" icon={<Plus className="size-4" />} onClick={onNew}>فاتورة جديدة لنفس العميل</Button>
      </div>
      {live.data?.paymentType === "Credit" && live.data.balance > 0 && (
        <p className="mt-4 flex items-center justify-center gap-1.5 text-xs text-muted"><AlertTriangle className="size-3.5" />قُيدت {money(live.data.balance)} ر.ي على ذمة العميل</p>
      )}
    </Card>
  );
}
