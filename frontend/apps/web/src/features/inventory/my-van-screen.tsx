import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, ClipboardCheck, PackageCheck, PackageOpen, Search, Truck } from "lucide-react";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { CountUp, Skeleton, stagger } from "../../components/ui/motion";
import { useCanSeeCost } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { formatDateTime } from "../archive/archive-api";
import { money } from "../catalog/catalog-api";
import { inventoryApi, kindLabels, qty, transferInfo } from "./inventory-api";

/**
 * «سيارتي»: مخزون المندوب المتحرك كما في تطبيقات Van Sales العالمية (SAP DSD، Salesforce Consumer Goods):
 * قيمة الحمولة، وبطاقة لكل صنف مع مؤشر الكمية، والتحويلات الواردة التي تنتظر تأكيد استلامه. القيمة بالتكلفة لمن يملك
 * catalog.cost.read وحده (F3.13)، فالمندوب يرى حمولته بالكميات: الخادم لا يرسل له التكلفة ولا القيمة.
 */
export function MyVanScreen() {
  const { open } = useWorkspace();
  const seeCost = useCanSeeCost();
  const [search, setSearch] = useState("");
  const van = useQuery({ queryKey: ["inventory", "my-van"], queryFn: inventoryApi.myVan, refetchInterval: 30_000 });
  const data = van.data;
  const go = (screen: string, title: string) => open({ key: screen, screen, title });

  const stock = useMemo(() => {
    const term = search.trim();
    return (data?.stock ?? []).filter((b) => !term || b.productName.includes(term) || b.productCode.includes(term.toUpperCase()));
  }, [data, search]);
  const maxQty = Math.max(1, ...(data?.stock ?? []).map((b) => b.quantity));
  const categories = useMemo(() => {
    const m = new Map<string, number>();
    for (const b of data?.stock ?? []) m.set(b.category, (m.get(b.category) ?? 0) + (seeCost ? b.value ?? 0 : b.quantity));
    return [...m.entries()].sort((a, b) => b[1] - a[1]);
  }, [data, seeCost]);

  if (van.isPending) return <div className="space-y-4"><Skeleton className="h-40 !rounded-2xl" /><Skeleton className="h-64 !rounded-xl" /></div>;
  if (!data?.van) return <Card><EmptyState icon={<Truck className="size-6" />} title="لا سيارة مسندة إليك" description="اطلب من أمين المستودع ربط سيارة توزيع باسمك." /></Card>;

  const v = data.van;
  const load = seeCost ? v.value ?? 0 : v.units;
  const amount = (n: number) => (seeCost ? money(n) : qty(n));
  const palette = ["#4f46e5", "#0891b2", "#16a34a", "#ea580c", "#db2777", "#64748b"];

  return (
    <section className="space-y-5">
      <PageHeader title="سيارتي" breadcrumb={["المخزون", "سيارتي"]} icon={<Truck className="size-5" />} subtitle="مخزونك المتحرك: كل حركة فيه مستندة إلى طلب أو تحويل أو بيع أو جرد" />

      {/* بطاقة الحمولة */}
      <div className="hero-panel animate-in relative overflow-hidden rounded-2xl p-5 text-white shadow-card" style={{ background: "linear-gradient(135deg, var(--sr-section-inventory), color-mix(in oklab, var(--sr-section-inventory) 55%, #0f172a))" }}>
        <Truck className="absolute -bottom-6 -start-4 size-40 opacity-10" />
        <div className="relative flex flex-wrap items-end justify-between gap-4">
          <div>
            <p className="text-sm opacity-80">{v.name} {v.plateNumber && <span dir="ltr" className="whitespace-nowrap ms-2 rounded bg-white/15 px-1.5 py-0.5 font-mono text-xs">{v.plateNumber}</span>}</p>
            <p className="mt-1 text-3xl font-bold tabular-nums"><CountUp value={Math.round(load)} /> <span className="text-base font-normal opacity-80">{seeCost ? "ر.ي" : "وحدة"}</span></p>
            <p className="mt-1 text-sm opacity-80">{v.skus} صنف{seeCost && ` · ${qty(v.units)} وحدة`}</p>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button size="sm" className="!bg-white/15 !text-white !ring-white/25 hover:!bg-white/25" icon={<PackageOpen className="size-4" />} onClick={() => go("inventory.requests", "طلبات المخزون")}>طلب تعبئة</Button>
            <Button size="sm" className="!bg-white/15 !text-white !ring-white/25 hover:!bg-white/25" icon={<ClipboardCheck className="size-4" />} onClick={() => go("inventory.counts", "الجرد والتسويات")}>جرد السيارة</Button>
          </div>
        </div>
        {categories.length > 0 && (
          <div className="relative mt-4">
            <div className="flex h-2 overflow-hidden rounded-full bg-white/15">
              {categories.map(([c, val], i) => <div key={c} title={c} style={{ width: `${(val / Math.max(1, load)) * 100}%`, background: palette[i % palette.length] }} className="border-e border-white/30 last:border-0" />)}
            </div>
            <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs opacity-90">
              {categories.map(([c, val], i) => <span key={c} className="flex items-center gap-1.5"><i className="size-2 rounded-full" style={{ background: palette[i % palette.length] }} />{c} · {amount(val)}</span>)}
            </div>
          </div>
        )}
      </div>

      {/* واردات تنتظر تأكيد الاستلام */}
      {data.incoming.length > 0 && (
        <Card className="!border-warning/40 ring-1 ring-warning/30">
          <div className="flex items-center gap-2 p-4 pb-2">
            <span className="grid size-8 place-items-center rounded-lg bg-warning-soft text-warning"><PackageCheck className="size-4" /></span>
            <div className="flex-1">
              <p className="font-bold">في الطريق إليك ({data.incoming.length})</p>
              <p className="text-xs text-muted">لا تدخل الكميات رصيدك حتى تؤكد استلامها — وأنت مسؤول عنها بعد التأكيد.</p>
            </div>
          </div>
          <ul className="divide-y divide-line">
            {data.incoming.map((t) => (
              <li key={t.id} className="flex flex-wrap items-center gap-3 px-4 py-3">
                <div className="min-w-0 flex-1">
                  <p className="text-sm font-semibold">{kindLabels[t.kind]} <span dir="ltr" className="whitespace-nowrap font-mono text-xs text-faint">{t.number}</span></p>
                  <p className="flex items-center gap-1 text-xs text-muted">{t.fromName} <ArrowLeft className="size-3" /> {t.toName} · {t.lines.length} صنف{seeCost && ` · ${money(t.value)}`} · {formatDateTime(t.dispatchedAtUtc)}</p>
                </div>
                <Badge tone={transferInfo[t.status].tone} dot>{transferInfo[t.status].label}</Badge>
                <Button size="sm" variant="primary" icon={<PackageCheck className="size-3.5" />} onClick={() => go("inventory.transfers", "التحويلات والاستلام")}>استلام</Button>
              </li>
            ))}
          </ul>
        </Card>
      )}

      {/* أصناف السيارة */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="font-bold">الحمولة الحالية</h2>
        <div className="relative w-full max-w-xs">
          <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-faint" />
          <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="ابحث في سيارتك…"
            className="w-full rounded-xl border border-line bg-surface py-2 pe-3 ps-9 text-sm outline-none focus:border-primary focus:ring-3 focus:ring-primary/15" />
        </div>
      </div>
      {stock.length === 0 && <Card><EmptyState icon={<Truck className="size-6" />} title={search ? "لا نتائج" : "السيارة فارغة"} description={search ? undefined : "اطلب تعبئة من المستودع لتبدأ البيع."} /></Card>}
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {stock.map((b, i) => {
          const low = b.quantity < 3;
          return (
            <article key={b.productId} style={stagger(i)} className="stagger lift rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <p className="truncate font-semibold">{b.productName}</p>
                  <p className="text-xs text-faint"><span dir="ltr" className="whitespace-nowrap font-mono">{b.productCode}</span> · {b.category}</p>
                </div>
                {low && <Badge tone="red">منخفض</Badge>}
              </div>
              <div className="mt-3 flex items-end justify-between">
                <p className={`text-2xl font-bold tabular-nums ${low ? "text-danger" : ""}`}>{qty(b.quantity)} <span className="text-xs font-normal text-muted">{b.unit}</span></p>
                {seeCost && <p className="text-xs text-muted tabular-nums">{money(b.value)} ر.ي</p>}
              </div>
              <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-surface-alt">
                <div className="h-full rounded-full transition-all" style={{ width: `${(b.quantity / maxQty) * 100}%`, background: low ? "var(--sr-danger)" : "var(--sr-section-inventory)" }} />
              </div>
            </article>
          );
        })}
      </div>
    </section>
  );
}
