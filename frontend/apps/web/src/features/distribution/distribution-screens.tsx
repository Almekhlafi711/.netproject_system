import { useEffect, useMemo, useState, type ReactNode } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  AlertTriangle, Ban, CalendarRange, CircleDollarSign, ClipboardList, FileText, Handshake, Megaphone, Minus, PackageCheck, Plus,
  ReceiptText, Scale, ShieldAlert, ShoppingCart, TrendingDown, TrendingUp, Truck, Undo2, Wallet,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, fmtNumber, toIso } from "../../lib/format";
import { useWorkspace } from "../../workspace/workspace";
import { MiniStat, DetailList } from "../../components/ui/detail";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { AreaChart } from "../../components/ui/charts";
import { DataTable, type Column } from "../../components/ui/data-table";
import { DateInput } from "../../components/ui/date-picker";
import { Badge, Field, SearchInput, SelectInput, TextArea, TextInput, StatusBadge, type StatusInfo } from "../../components/ui/fields";
import { FilterMenu } from "../../components/ui/popover";
import { Segmented } from "../../components/ui/segmented";
import { Drawer, Modal } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { amount, compact, pct, profitApi, type RankRow } from "../profitability/profit-api";
import { MarginPill, PeriodPicker, periodText, usePeriod } from "../profitability/profit-common";
import { RankShift } from "../profitability/profit-dashboard";
import {
  distributionApi, kindInfo, methodLabel, newKey, statusInfo,
  type CampaignRow, type CatalogItem, type OrderDetail, type OrderProfitPreview, type OrderRow, type PartnerRow, type ReceiptRow, type ReturnRow, type ShipmentRow,
} from "./distribution-api";

// ============================================================================
// قناة الموزعين والوكلاء (FR-15، UC-32/33): لوحة القناة، والطلبيات وإدخالها من كتالوج المستودع، ومستند الطلبية،
// والتحصيل والمرتجعات والشحنات والحملات، وكشف حساب الشريك. كل شريك مركز ربحية مستقل (FR-26): تظهر بجوار
// مسحوباته ربحيته الصافية بعد الخصم التجاري والحوافز والنقل والائتمان والترويج.
// ============================================================================

const usePartners = () => useQuery({ queryKey: ["dist", "partners"], queryFn: () => distributionApi.overview(), staleTime: 60_000, select: (o) => o.partners });

/** نسبة استخدام الحد الائتماني (الرصيد ÷ الحد، كما يحسبها الخادم) بشريط ملون؛ ما فوق 100% تجاوز. */
function CreditBar({ percent, limit }: { percent: number; limit: number }) {
  if (!limit) return <span className="text-xs text-faint">بلا حد ائتماني</span>;
  const ratio = percent / 100;
  const tone = ratio >= 1 ? "bg-danger" : ratio >= 0.8 ? "bg-warning" : "bg-success";
  return (
    <div>
      <div className="mb-1 flex justify-between text-[11px] text-muted">
        <span>الائتمان المستخدم</span>
        <span className={`tabular-nums ${ratio >= 1 ? "font-bold text-danger" : ""}`}>{pct(percent)} من {amount(limit)}{ratio >= 1 && " — متجاوز"}</span>
      </div>
      <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className={`h-full rounded-full ${tone}`} style={{ width: `${Math.min(ratio, 1) * 100}%` }} /></div>
    </div>
  );
}

// ---------------------------------------------------------------------------

/** لوحة القناة: المسحوبات والتحصيل والذمم لكل شريك، وربحيته الصافية بجوار حجم مسحوباته. */
export function DistributionDashboardScreen() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const period = usePeriod(30);
  const [creating, setCreating] = useState(false);
  const overview = useQuery({ queryKey: ["dist", "overview", period.from, period.to], queryFn: () => distributionApi.overview(period.from, period.to), placeholderData: (p) => p });
  const canProfit = can(user, Permissions.profitability.read);
  const profit = useQuery({
    queryKey: ["profit", "ranking", "Partner", { from: period.from, to: period.to }],
    queryFn: () => profitApi.ranking("Partner", { from: period.from, to: period.to }),
    enabled: canProfit,
  });
  const o = overview.data;
  const profitOf = (id: string) => profit.data?.rows.find((r) => r.id === id);
  const partners = [...(o?.partners ?? [])].sort((a, b) => b.purchases - a.purchases);
  const topBuyer = partners[0];
  const topBuyerProfit = topBuyer ? profitOf(topBuyer.id) : undefined;

  return (
    <section className="space-y-5">
      <PageHeader title="قناة الموزعين والوكلاء" breadcrumb={["الموزعون والوكلاء", "لوحة القناة"]} icon={<Handshake className="size-5" />}
        subtitle={o ? `${periodText(o.from, o.to)} · ${o.partners.length} شريك` : "…"}
        actions={<>
          <PeriodPicker period={period} />
          {can(user, Permissions.distribution.manage) && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>طلبية جديدة</Button>}
        </>} />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-6">
        <StatCard label="المسحوبات" value={compact(o?.purchases ?? 0)} icon={<ShoppingCart className="size-5" />} hint={`${amount(o?.purchases ?? 0)} بعد الخصم التجاري`} />
        <StatCard label="الخصم التجاري" value={compact(o?.tradeDiscount ?? 0)} tone="warning" icon={<TrendingDown className="size-5" />} hint={amount(o?.tradeDiscount ?? 0)} />
        <StatCard label="المحصّل" value={compact(o?.collected ?? 0)} tone="success" icon={<Wallet className="size-5" />} hint={amount(o?.collected ?? 0)} />
        <StatCard label="الرصيد القائم" value={compact(o?.balance ?? 0)} tone="info" icon={<Scale className="size-5" />} hint={amount(o?.balance ?? 0)} />
        <StatCard label="المتأخر عن الأجل" value={compact(o?.overdue ?? 0)} tone="danger" icon={<AlertTriangle className="size-5" />} hint={amount(o?.overdue ?? 0)} />
        <StatCard label="بانتظار الاعتماد" value={o?.pendingOrders ?? 0} tone="warning" icon={<ShieldAlert className="size-5" />}
          onClick={() => open({ key: "dist.orders:pending", screen: "dist.orders", title: "طلبيات بانتظار الاعتماد", params: { status: "PendingApproval" } })} />
      </div>

      {canProfit && topBuyer && topBuyerProfit && topBuyerProfit.profitRank > 1 && (
        <div className="flex flex-wrap items-center gap-3 rounded-xl bg-warning-soft p-4 text-sm">
          <TrendingDown className="size-5 text-warning" />
          <p className="min-w-0 flex-1">
            <b>{topBuyer.name}</b> الأعلى مسحوبات ({amount(topBuyer.purchases)}) لكنه {topBuyerProfit.statement.netProfit < 0 ? <b className="text-danger">خاسر فعلياً بصافي {amount(topBuyerProfit.statement.netProfit)}</b> : <>الـ{topBuyerProfit.profitRank} في صافي الربح</>} بعد الخصم التجاري والحوافز والنقل والائتمان والترويج (FR-27).
          </p>
          <Button size="sm" icon={<TrendingUp className="size-3.5" />} onClick={() => open({ key: "profit.centers", screen: "profit.centers", title: "مراكز الربحية" })}>ترتيب مراكز الربحية</Button>
        </div>
      )}

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1fr_1.4fr]">
        <Card>
          <h3 className="mb-1 font-bold">المسحوبات والتحصيل اليومي</h3>
          <p className="mb-3 text-xs text-muted">المسحوبات بالبنفسجي، والتحصيل بالخط الأخضر المتقطع</p>
          {o ? (
            <AreaChart height={220} format={amount} label="المسحوبات" color="var(--sr-section-dist)"
              data={o.daily.map((d) => ({ label: fmtDate(d.date, { day: "numeric", month: "short" }), value: d.purchases }))}
              compare={{ values: o.daily.map((d) => d.collected), color: "var(--sr-success)", label: "التحصيل" }} />
          ) : <Skeleton className="h-52" />}
          {o && (
            <div className="mt-3 grid grid-cols-2 gap-2 text-xs">
              <span className="rounded-lg bg-surface-alt p-2">تكلفة النقل <b className="block text-sm tabular-nums">{amount(o.shippingCost)}</b></span>
              <span className="rounded-lg bg-surface-alt p-2">الحملات الترويجية <b className="block text-sm tabular-nums">{amount(o.promotionCost)}</b></span>
            </div>
          )}
        </Card>

        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {overview.isPending && [0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-56 !rounded-2xl" />)}
          {partners.map((p, i) => <PartnerCard key={p.id} p={p} profit={profitOf(p.id)} index={i} />)}
          {o && partners.length === 0 && <EmptyState icon={<Handshake className="size-6" />} title="لا شركاء" description="أضف الموزعين والوكلاء من «العملاء ← الموزعون والوكلاء»." />}
        </div>
      </div>

      <NewOrderModal open={creating} onClose={() => setCreating(false)} />
    </section>
  );
}

function PartnerCard({ p, profit, index }: { p: PartnerRow; profit?: RankRow; index: number }) {
  const { open } = useWorkspace();
  return (
    <Card className="stagger" style={stagger(index)}>
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <p className="flex items-center gap-2 font-bold"><span className="truncate">{p.name}</span><Badge tone={kindInfo[p.kind].tone}>{kindInfo[p.kind].label}</Badge></p>
          <p className="text-xs text-muted">{p.code} · {p.territoryName ?? "بلا منطقة"} · خصم {fmtNumber(p.tradeDiscountPercent, 1)}% · أجل {p.termDays} يوماً</p>
        </div>
        {p.lastOrder && <span className="shrink-0 text-[11px] text-faint">آخر طلبية {fmtDate(p.lastOrder, { day: "numeric", month: "short" })}</span>}
      </div>
      <div className="mt-3 grid grid-cols-3 gap-2 text-center">
        <span className="rounded-lg bg-surface-alt p-2"><span className="block text-[11px] text-muted">المسحوبات</span><b className="tabular-nums">{amount(p.purchases)}</b></span>
        <span className="rounded-lg bg-surface-alt p-2"><span className="block text-[11px] text-muted">الرصيد</span><b className="tabular-nums">{amount(p.balance)}</b></span>
        <span className={`rounded-lg p-2 ${p.overdue > 0 ? "bg-danger-soft text-danger" : "bg-surface-alt"}`}><span className="block text-[11px]">متأخر</span><b className="tabular-nums">{amount(p.overdue)}</b></span>
      </div>
      <div className="mt-3"><CreditBar percent={p.creditUsed} limit={p.creditLimit} /></div>
      {profit && (
        <div className="mt-3 flex items-center justify-between gap-2 rounded-lg bg-surface-alt/70 px-3 py-2 text-sm">
          <span className="text-xs text-muted">صافي الربح</span>
          <span className="flex items-center gap-2">
            <b className={`tabular-nums ${profit.statement.netProfit < 0 ? "text-danger" : "text-success"}`}>{amount(profit.statement.netProfit)}</b>
            <MarginPill value={profit.statement.netMargin} />
            <RankShift sales={profit.salesRank} profit={profit.profitRank} />
          </span>
        </div>
      )}
      <div className="mt-3 flex flex-wrap gap-2">
        <Button size="sm" icon={<FileText className="size-3.5" />} onClick={() => open({ key: `dist.account:${p.id}`, screen: "dist.account", title: `حساب ${p.name}`, params: { partnerId: p.id } })}>كشف الحساب</Button>
        <Button size="sm" icon={<ClipboardList className="size-3.5" />} onClick={() => open({ key: `dist.orders:${p.id}`, screen: "dist.orders", title: `طلبيات ${p.name}`, params: { partnerId: p.id } })}>الطلبيات ({p.orders})</Button>
        {profit && <Button size="sm" variant="ghost" icon={<TrendingUp className="size-3.5" />} onClick={() => open({ key: `profit.operations:${p.id}`, screen: "profit.operations", title: `ربحية ${p.name}`, params: { partnerId: p.id } })}>ربحيته</Button>}
      </div>
    </Card>
  );
}

// ---------------------------------------------------------------------------

type Status = "" | "Posted" | "PendingApproval" | "Rejected" | "Cancelled";

/** طلبيات الموزعين والوكلاء: الحالة والقيمة والمسدد والرصيد، والمتأخرة مميزة. */
export function PartnerOrdersScreen({ params }: { params?: Record<string, string> }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const partners = usePartners();
  const [status, setStatus] = useState<Status>((params?.status as Status) ?? "");
  const [partnerId, setPartnerId] = useState(params?.partnerId ?? "");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const q = { page, pageSize: 25, search, partnerId: partnerId || undefined, status: status || undefined };
  const orders = useQuery({ queryKey: ["dist", "orders", q], queryFn: () => distributionApi.orders(q), placeholderData: (p) => p });

  const columns: Column<OrderRow>[] = [
    { key: "number", header: "الطلبية", value: (o) => o.number ?? "", render: (o) => <span><b className="font-mono text-xs">{o.number ?? "— (بلا رقم بعد)"}</b><span className="block text-[11px] text-muted">{o.lines} صنف · {o.recordedByName}</span></span> },
    { key: "partner", header: "الشريك", value: (o) => o.partnerName, render: (o) => <span className="flex items-center gap-1.5">{o.partnerName}<Badge tone={kindInfo[o.partnerKind].tone}>{kindInfo[o.partnerKind].label}</Badge></span> },
    { key: "date", header: "التاريخ / الاستحقاق", value: (o) => o.orderDate, render: (o) => <span>{fmtDate(o.orderDate)}<span className={`block text-[11px] ${o.overdue ? "font-bold text-danger" : "text-muted"}`}>يستحق {fmtDate(o.dueDate)}{o.overdue && " · متأخرة"}</span></span> },
    { key: "gross", header: "بسعر القائمة", value: (o) => o.gross, render: (o) => <span className="tabular-nums">{amount(o.gross)}</span>, hidden: true },
    { key: "discount", header: "الخصم التجاري", value: (o) => o.tradeDiscount, hidden: true, render: (o) => <span className="tabular-nums text-warning">{amount(o.tradeDiscount)}</span> },
    { key: "total", header: "الإجمالي", value: (o) => o.total, render: (o) => <b className="tabular-nums">{amount(o.total)}</b> },
    { key: "paid", header: "المسدد", value: (o) => o.paid, hidden: true, render: (o) => <span className="tabular-nums text-success">{amount(o.paid)}</span> },
    { key: "balance", header: "الرصيد", value: (o) => o.balance, render: (o) => <b className={`tabular-nums ${o.overdue ? "text-danger" : ""}`}>{amount(o.balance)}</b> },
    { key: "status", header: "الحالة", value: (o) => statusInfo[o.status].label, render: (o) => <StatusBadge map={statusInfo} value={o.status} /> },
  ];

  return (
    <section className="space-y-4">
      <PageHeader title="طلبيات الموزعين والوكلاء" breadcrumb={["الموزعون والوكلاء", "الطلبيات"]} icon={<ClipboardList className="size-5" />}
        subtitle={orders.data ? `${orders.data.totalCount} طلبية` : "…"}
        actions={can(user, Permissions.distribution.manage) && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>طلبية جديدة</Button>} />
      <DataTable columns={columns} rows={orders.data?.items} rowKey={(o) => o.id} total={orders.data?.totalCount} page={page} pageSize={25} onPageChange={setPage}
        isLoading={orders.isPending} error={orders.error ? errorMessage(orders.error) : null} exportName="partner-orders" emptyText="لا طلبيات." quickSearch={false}
        filters={<>
          <Segmented aria-label="حالة الطلبية" value={status} onChange={(s) => { setStatus(s); setPage(1); }}
            options={[{ value: "" as Status, label: "الكل" }, { value: "Posted", label: "مرحّلة" }, { value: "PendingApproval", label: "بانتظار الاعتماد" }, { value: "Rejected", label: "مرفوضة" }, { value: "Cancelled", label: "ملغاة" }]} />
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="رقم الطلبية أو الشريك…" /></div>
          <FilterMenu active={partnerId ? 1 : 0} onClear={() => { setPartnerId(""); setPage(1); }}>
            <Field label="الشريك">
              <SelectInput value={partnerId} onChange={(e) => { setPartnerId(e.target.value); setPage(1); }} placeholder="كل الشركاء"
                options={(partners.data ?? []).map((p) => ({ value: p.id, label: `${p.name} (${kindInfo[p.kind].label})` }))} />
            </Field>
          </FilterMenu>
        </>}
        onRowOpen={(o) => open({ key: `dist.order:${o.id}`, screen: "dist.order", title: o.number ?? "طلبية", params: { id: o.id } })} />
      <NewOrderModal open={creating} onClose={() => setCreating(false)} partnerId={partnerId || undefined} />
    </section>
  );
}

// ---------------------------------------------------------------------------

/**
 * إدخال طلبية شريك من كتالوج المستودع: الأسعار من القائمة الافتراضية، والخصم التجاري من عقد الشريك، والمتاح
 * من رصيد المستودع، وشريحة الحافز التي ستبلغها كمية الشهر. إن تجاوز الإجمالي الائتمان المتاح تُرسل للاعتماد (BR-06).
 */
export function NewOrderModal({ open: isOpen, onClose, partnerId: initial }: { open: boolean; onClose: () => void; partnerId?: string }) {
  const { open } = useWorkspace();
  const partners = usePartners();
  const [partnerId, setPartnerId] = useState(initial ?? "");
  const [lines, setLines] = useState<Record<string, number>>({});
  const [search, setSearch] = useState("");
  const [notes, setNotes] = useState("");
  const [key, setKey] = useState(newKey);
  const catalog = useQuery({ queryKey: ["dist", "catalog", partnerId], queryFn: () => distributionApi.catalog(partnerId), enabled: isOpen && !!partnerId });
  const c = catalog.data;

  const items = useMemo(() => (c?.items ?? []).filter((x) => !search || x.name.includes(search) || x.code.includes(search) || x.category.includes(search)), [c, search]);
  const chosen = (c?.items ?? []).filter((x) => (lines[x.productId] ?? 0) > 0);
  const totals = chosen.reduce((t, x) => {
    const qty = lines[x.productId] ?? 0;
    const gross = qty * x.price;
    const discount = Math.round(gross * (c?.tradeDiscountPercent ?? 0) / 100);
    const net = gross - discount;
    const tax = Math.round(net * x.taxRate / 100);
    return { qty: t.qty + qty, gross: t.gross + gross, discount: t.discount + discount, net: t.net + net, tax: t.tax + tax };
  }, { qty: 0, gross: 0, discount: 0, net: 0, tax: 0 });
  const total = totals.net + totals.tax;
  const overCredit = !!c && c.creditLimit > 0 && total > c.availableCredit;
  const overStock = chosen.some((x) => (lines[x.productId] ?? 0) > x.available);
  const monthQty = (c?.monthQuantity ?? 0) + totals.qty;
  const tiers = [...(c?.tiers ?? [])].sort((a, b) => a.minQuantity - b.minQuantity);
  const reached = [...tiers].reverse().find((t) => monthQty >= t.minQuantity);
  const next = tiers.find((t) => monthQty < t.minQuantity);

  // ربحية الطلبية المتوقعة قبل التوريد (FR-30): تُحتسب في الخادم بالمحرك نفسه بعد توقف الكتابة لحظة
  // التوقيع نصاً: يتغير فقط بتغير الشريك أو الكميات، فلا يُعاد الطلب مع كل إعادة رسم
  const signature = JSON.stringify({ partnerId, lines: chosen.map((x) => ({ productId: x.productId, quantity: lines[x.productId]! })) });
  const [debounced, setDebounced] = useState<{ partnerId: string; lines: { productId: string; quantity: number }[] }>(() => JSON.parse(signature));
  useEffect(() => {
    const t = setTimeout(() => setDebounced(JSON.parse(signature)), 450);
    return () => clearTimeout(t);
  }, [signature]);
  const preview = useQuery({
    queryKey: ["dist", "preview", debounced],
    queryFn: () => distributionApi.preview(debounced),
    enabled: isOpen && !!debounced.partnerId && debounced.lines.length > 0 && !overStock,
    placeholderData: (prev) => prev,
  });
  const pv = debounced.lines.length > 0 ? preview.data : undefined;
  const needsApproval = pv?.needsApproval ?? overCredit;

  const reset = () => { setLines({}); setSearch(""); setNotes(""); setKey(newKey()); };
  const save = useAction({
    run: () => distributionApi.createOrder(key, { partnerId, lines: chosen.map((x) => ({ productId: x.productId, quantity: lines[x.productId]! })), notes: notes || undefined }),
    failure: "تعذر حفظ الطلبية",
    invalidate: [["dist"]],
    onSuccess: (r) => {
      if (r.status === "Posted") toast.success(`رُحّلت الطلبية ${r.number}`, `صُرفت من المستودع بإجمالي ${amount(r.total)}`);
      else toast.info("أُرسلت للاعتماد", pv?.reasons.join(" · ") || `الإجمالي ${amount(r.total)} يحتاج قراراً قبل الصرف.`);
      reset();
      onClose();
      open({ key: `dist.order:${r.id}`, screen: "dist.order", title: r.number ?? "طلبية", params: { id: r.id } });
    },
  });
  const setQty = (item: CatalogItem, qty: number) => setLines((l) => ({ ...l, [item.productId]: Math.max(0, Math.round(qty)) }));

  return (
    <Modal open={isOpen} onClose={onClose} size="lg" title="طلبية شريك جديدة"
      footer={<>
        <span className="me-auto text-sm">الإجمالي <b className="text-lg tabular-nums">{amount(total)}</b></span>
        <Button onClick={onClose}>إلغاء</Button>
        <Button variant="primary" icon={<PackageCheck className="size-4" />} loading={save.isPending} disabled={!partnerId || chosen.length === 0 || overStock} onClick={() => save.mutate()}>
          {needsApproval ? "إرسال للاعتماد" : "ترحيل وصرف"}
        </Button>
      </>}>
      <div className="space-y-4">
        <Field label="الشريك" required>
          <SelectInput value={partnerId} onChange={(e) => { setPartnerId(e.target.value); reset(); }} placeholder="اختر الموزع أو الوكيل"
            options={(partners.data ?? []).filter((p) => p.isActive).map((p) => ({ value: p.id, label: `${p.name} — ${kindInfo[p.kind].label}، خصم ${fmtNumber(p.tradeDiscountPercent, 1)}%` }))} />
        </Field>

        {catalog.isPending && partnerId && <Skeleton className="h-40" />}
        {c && (
          <>
            <div className="grid grid-cols-1 gap-2 text-xs sm:grid-cols-4">
              <span className="rounded-lg bg-surface-alt p-2">الخصم التجاري<b className="block text-sm">{fmtNumber(c.tradeDiscountPercent, 1)}%</b></span>
              <span className="rounded-lg bg-surface-alt p-2">الأجل<b className="block text-sm">{c.termDays} يوماً</b></span>
              <span className={`rounded-lg p-2 ${overCredit ? "bg-warning-soft text-warning" : "bg-surface-alt"}`}>الائتمان المتاح<b className="block text-sm tabular-nums">{c.creditLimit ? amount(c.availableCredit) : "بلا حد"}</b></span>
              <span className="rounded-lg bg-surface-alt p-2">المستودع<b className="block truncate text-sm">{c.warehouseName ?? "—"}</b></span>
            </div>
            {tiers.length > 0 && (
              <p className="rounded-lg bg-info-soft p-2.5 text-xs text-info">
                كمية الشهر بعد هذه الطلبية <b className="tabular-nums">{fmtNumber(monthQty, 0)}</b> وحدة
                {reached ? ` · شريحة الحافز ${fmtNumber(reached.bonusPercent, 1)}%` : " · دون أول شريحة حافز"}
                {next && ` · تبقى ${fmtNumber(next.minQuantity - monthQty, 0)} لشريحة ${fmtNumber(next.bonusPercent, 1)}%`}
              </p>
            )}
            {overCredit && <p className="flex items-center gap-2 rounded-lg bg-warning-soft p-2.5 text-sm text-warning"><ShieldAlert className="size-4" />الإجمالي يتجاوز الائتمان المتاح: تُحفظ الطلبية بلا رقم ولا صرف حتى يعتمدها مدير المبيعات (BR-06).</p>}
            <SearchInput value={search} onChange={setSearch} placeholder="ابحث في الأصناف…" />
            <div className="max-h-72 overflow-y-auto rounded-xl ring-1 ring-line">
              <table className="w-full text-sm">
                <thead className="sticky top-0 bg-surface-alt text-xs text-muted"><tr>
                  <th className="p-2 text-start font-medium">الصنف</th><th className="p-2 text-end font-medium">السعر</th><th className="p-2 text-end font-medium">المتاح</th><th className="p-2 text-center font-medium">الكمية</th><th className="p-2 text-end font-medium">الصافي</th>
                </tr></thead>
                <tbody>
                  {items.map((x) => {
                    const qty = lines[x.productId] ?? 0;
                    const net = qty * x.price * (1 - c.tradeDiscountPercent / 100);
                    return (
                      <tr key={x.productId} className={`border-t border-line ${qty > 0 ? "bg-primary-soft/40" : ""}`}>
                        <td className="p-2"><b>{x.name}</b><span className="block text-[11px] text-muted">{x.code} · {x.category} · {x.unit}</span></td>
                        <td className="p-2 text-end tabular-nums">{amount(x.price)}</td>
                        <td className={`p-2 text-end tabular-nums ${qty > x.available ? "font-bold text-danger" : "text-muted"}`}>{fmtNumber(x.available, 0)}</td>
                        <td className="p-2">
                          <span className="flex items-center justify-center gap-1">
                            <button type="button" aria-label="إنقاص" className="rounded-md p-1 hover:bg-surface-alt" onClick={() => setQty(x, qty - 10)}><Minus className="size-3.5" /></button>
                            <TextInput type="number" value={qty || ""} onChange={(e) => setQty(x, Number(e.target.value))} className="!w-20 text-center" aria-label={`كمية ${x.name}`} />
                            <button type="button" aria-label="زيادة" className="rounded-md p-1 hover:bg-surface-alt" onClick={() => setQty(x, qty + 10)}><Plus className="size-3.5" /></button>
                          </span>
                        </td>
                        <td className="p-2 text-end tabular-nums">{qty ? amount(net) : "—"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
            <div className="grid grid-cols-2 gap-2 rounded-xl bg-surface-alt p-3 text-sm sm:grid-cols-5">
              <span>الأصناف<b className="block tabular-nums">{chosen.length}</b></span>
              <span>بسعر القائمة<b className="block tabular-nums">{amount(totals.gross)}</b></span>
              <span className="text-warning">الخصم التجاري<b className="block tabular-nums">−{amount(totals.discount)}</b></span>
              <span>الضريبة<b className="block tabular-nums">{amount(totals.tax)}</b></span>
              <span className="font-bold">الإجمالي<b className="block text-base tabular-nums">{amount(total)}</b></span>
            </div>
            {pv && <OrderProfitPanel p={pv.profit} fetching={preview.isFetching} />}
            <Field label="ملاحظات"><TextInput value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="اختياري" /></Field>
          </>
        )}
      </div>
    </Modal>
  );
}

/**
 * ربحية الطلبية المتوقعة قبل التوريد: من مجمل الربح إلى صافيه بعد تكاليف القناة. الخاسرة تُوقف بلا صرف حتى قرار الإدارة،
 * وما قُدّر من تاريخ الشريك (النقل والترويج) معلَّم تقديراً.
 */
function OrderProfitPanel({ p, fetching }: { p: OrderProfitPreview; fetching: boolean }) {
  return (
    <div className={`rounded-xl ring-1 transition-opacity ${p.loss ? "ring-danger/40" : "ring-success/30"} ${fetching ? "opacity-60" : ""}`}>
      <div className={`flex flex-wrap items-center justify-between gap-2 rounded-t-xl px-3 py-2.5 ${p.loss ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>
        <span className="flex items-center gap-2 text-sm font-semibold">{p.loss ? <TrendingDown className="size-4" /> : <TrendingUp className="size-4" />}ربحية الطلبية المتوقعة للشركة</span>
        <span className="text-sm font-bold tabular-nums">صافي {amount(p.netProfit)} · {fmtNumber(p.netMargin, 1)}%</span>
      </div>
      <table className="w-full text-[13px]">
        <tbody>
          <tr className="border-t border-line"><td className="px-3 py-1.5">صافي الطلبية بعد الخصم التجاري</td><td className="px-3 py-1.5 text-end tabular-nums">{amount(p.netSales)}</td></tr>
          <tr className="border-t border-line"><td className="px-3 py-1.5">تكلفة البضاعة</td><td className="px-3 py-1.5 text-end tabular-nums text-danger/80">{amount(-p.cogs)}</td></tr>
          <tr className="border-t border-line bg-surface-alt/60 font-semibold"><td className="px-3 py-1.5">مجمل الربح</td><td className="px-3 py-1.5 text-end tabular-nums">{amount(p.grossProfit)}</td></tr>
          {p.costs.map((c) => (
            <tr key={c.key} className="border-t border-line" title={c.basis}>
              <td className="px-3 py-1.5">{c.name}{c.estimated && <Badge tone="slate">تقدير</Badge>}<span className="block text-[11px] text-faint">{c.basis}</span></td>
              <td className="px-3 py-1.5 text-end tabular-nums text-danger/80">{amount(-c.amount)}</td>
            </tr>
          ))}
          <tr className={`border-t border-line font-bold ${p.loss ? "text-danger" : "text-success"}`}><td className="px-3 py-2">صافي الربح</td><td className="px-3 py-2 text-end tabular-nums">{amount(p.netProfit)}</td></tr>
        </tbody>
      </table>
      {p.loss && (
        <p className="flex items-start gap-2 border-t border-danger/20 px-3 py-2.5 text-sm text-danger">
          <ShieldAlert className="mt-0.5 size-4 shrink-0" />
          <span><b>طلبية غير مربحة:</b> {p.summary}. تُحفظ بلا رقم ولا صرف وتُرفع لقرار الإدارة بأرقامها (وقف التوريد أو تعديل الخصم والائتمان).</span>
        </p>
      )}
    </div>
  );
}

// ---------------------------------------------------------------------------

/** مستند طلبية الشريك: الأسطر والقيم، وما سُدّد ورُدّ وشُحن، والإجراءات المتاحة بحسب الحالة. */
export function PartnerOrderScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const { user } = useAuth();
  const { open } = useWorkspace();
  const order = useQuery({ queryKey: ["dist", "order", id], queryFn: () => distributionApi.order(id), enabled: !!id });
  const [modal, setModal] = useState<"" | "receipt" | "return" | "shipment">("");
  const cancel = useAction({
    run: () => distributionApi.cancelOrder(id),
    success: "أُلغيت الطلبية",
    failure: "تعذر الإلغاء",
    invalidate: [["dist"]],
  });
  const d = order.data;
  const manage = can(user, Permissions.distribution.manage);

  if (order.isPending) return <Skeleton className="h-96 !rounded-2xl" />;
  if (!d) return <EmptyState icon={<ClipboardList className="size-6" />} title="الطلبية غير موجودة" description={order.error ? errorMessage(order.error) : undefined} />;
  const posted = d.status === "Posted";

  return (
    <section className="space-y-5">
      <PageHeader title={d.number ?? "طلبية بانتظار الاعتماد"} breadcrumb={["الموزعون والوكلاء", "الطلبيات", d.number ?? "—"]} icon={<ClipboardList className="size-5" />}
        subtitle={<span className="flex flex-wrap items-center gap-2"><Badge tone={statusInfo[d.status].tone}>{statusInfo[d.status].label}</Badge>{d.partnerName} ({d.partnerCode})<Badge tone={kindInfo[d.partnerKind].tone}>{kindInfo[d.partnerKind].label}</Badge> · {fmtDate(d.orderDate)} · أجل {d.termDays} يوماً</span>}
        actions={<>
          {posted && manage && d.balance > 0 && <Button variant="primary" icon={<Wallet className="size-4" />} onClick={() => setModal("receipt")}>تحصيل</Button>}
          {posted && manage && <Button icon={<Undo2 className="size-4" />} onClick={() => setModal("return")}>مرتجع</Button>}
          {posted && manage && <Button icon={<Truck className="size-4" />} onClick={() => setModal("shipment")}>شحنة</Button>}
          {d.status === "PendingApproval" && manage && <Button variant="danger" icon={<Ban className="size-4" />} loading={cancel.isPending} onClick={() => cancel.mutate()}>إلغاء</Button>}
          {posted && can(user, Permissions.profitability.read) && (
            <Button icon={<TrendingUp className="size-4" />} onClick={() => open({ key: `profit.operation:${d.id}`, screen: "profit.operation", title: `ربحية ${d.number}`, params: { id: d.id } })}>ربحيتها</Button>
          )}
          <Button icon={<FileText className="size-4" />} onClick={() => open({ key: `dist.account:${d.partnerId}`, screen: "dist.account", title: `حساب ${d.partnerName}`, params: { partnerId: d.partnerId } })}>كشف الحساب</Button>
        </>} />

      {d.status === "PendingApproval" && (
        <div className="flex flex-wrap items-center gap-3 rounded-xl bg-warning-soft p-4 text-sm">
          <ShieldAlert className="size-5 text-warning" />
          <p className="min-w-0 flex-1">
            {d.expectedNetProfit !== null && d.expectedNetProfit < 0
              ? <><b className="text-danger">طلبية غير مربحة: صافي ربحها المتوقع {amount(d.expectedNetProfit)}</b> — أُوقفت قبل التوريد لقرار الإدارة (وقف التوريد أو تعديل الخصم والائتمان). </>
              : null}
            {d.expectedNetProfit === null || d.expectedNetProfit >= 0 || d.exposure > 0
              ? <>التعرض بعدها {amount(d.exposure)}. لا رقم ولا صرف حتى يُعتمد قرارها.</>
              : null}
          </p>
          {can(user, Permissions.governance.approvalsDecide) && <Button size="sm" onClick={() => open({ key: "gov.approvals", screen: "gov.approvals", title: "مركز الاعتمادات" })}>مركز الاعتمادات</Button>}
        </div>
      )}
      {d.decisionNote && <p className="rounded-lg bg-surface-alt p-3 text-sm">قرار {d.decidedByName}: «{d.decisionNote}»</p>}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4 xl:grid-cols-7">
        <MiniStat label="بسعر القائمة" value={amount(d.gross)} />
        <MiniStat label={`الخصم التجاري ${fmtNumber(d.tradeDiscountPercent, 1)}%`} value={`\u200E−${amount(d.tradeDiscount)}`} tone="warning" />
        <MiniStat label="الصافي + الضريبة" value={amount(d.total)} sub={`ضريبة ${amount(d.tax)}`} />
        <MiniStat label="المسدد" value={amount(d.paid)} tone="success" />
        <MiniStat label="المرتجع" value={amount(d.returned)} />
        <MiniStat label="الرصيد" value={amount(d.balance)} sub={`يستحق ${fmtDate(d.dueDate)}`} tone={d.balance > 0 && new Date(d.dueDate) < new Date() ? "danger" : undefined} />
        {d.expectedNetProfit !== null && <MiniStat label="صافي الربح المتوقع عند الإدخال" value={amount(d.expectedNetProfit)} tone={d.expectedNetProfit < 0 ? "danger" : "success"} />}
      </div>

      <Card padded={false}>
        <h3 className="border-b border-line p-4 font-bold">الأسطر</h3>
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="bg-surface-alt/60 text-xs text-muted"><tr>
              <th className="p-3 text-start font-medium">الصنف</th><th className="p-3 text-end font-medium">الكمية</th><th className="p-3 text-end font-medium">سعر القائمة</th>
              <th className="p-3 text-end font-medium">الإجمالي</th><th className="p-3 text-end font-medium">الخصم التجاري</th><th className="p-3 text-end font-medium">الصافي</th>
              <th className="p-3 text-end font-medium">الضريبة</th><th className="p-3 text-end font-medium">المرتجع</th>
            </tr></thead>
            <tbody>
              {d.lines.map((l) => (
                <tr key={l.productId} className="border-t border-line">
                  <td className="p-3"><b>{l.name}</b><span className="block text-[11px] text-muted">{l.code} · {l.category}</span></td>
                  <td className="p-3 text-end tabular-nums">{fmtNumber(l.quantity, 0)} <span className="text-xs text-muted">{l.unit}</span></td>
                  <td className="p-3 text-end tabular-nums">{amount(l.listPrice)}</td>
                  <td className="p-3 text-end tabular-nums">{amount(l.gross)}</td>
                  <td className="p-3 text-end tabular-nums text-warning">{amount(l.tradeDiscount)}</td>
                  <td className="p-3 text-end font-bold tabular-nums">{amount(l.net)}</td>
                  <td className="p-3 text-end tabular-nums">{amount(l.tax)}</td>
                  <td className="p-3 text-end tabular-nums">{l.returnedQuantity ? fmtNumber(l.returnedQuantity, 0) : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <DocList title="التحصيلات" icon={<Wallet className="size-4" />} docs={d.receipts} empty="لم يُحصّل شيء بعد" />
        <DocList title="المرتجعات" icon={<Undo2 className="size-4" />} docs={d.returns} empty="لا مرتجعات" />
        <DocList title="الشحنات" icon={<Truck className="size-4" />} docs={d.shipments} empty="لم تُسجل شحنة" />
      </div>
      <p className="text-xs text-muted">سجّلها {d.recordedByName}{d.postedAtUtc && ` · رُحّلت ${fmtDateTime(d.postedAtUtc)}`}{d.notes && ` · ${d.notes}`}</p>

      <ReceiptModal open={modal === "receipt"} onClose={() => setModal("")} partnerId={d.partnerId} order={d} />
      <ReturnModal open={modal === "return"} onClose={() => setModal("")} order={d} />
      <ShipmentModal open={modal === "shipment"} onClose={() => setModal("")} partnerId={d.partnerId} orderIds={[d.id]} />
    </section>
  );
}


function DocList({ title, icon, docs, empty }: { title: string; icon: ReactNode; docs: OrderDetail["receipts"]; empty: string }) {
  return (
    <Card>
      <h3 className="mb-3 flex items-center gap-2 font-bold">{icon}{title}<span className="text-xs font-normal text-muted">({docs.length})</span></h3>
      {docs.length === 0 ? <p className="text-sm text-faint">{empty}</p> : (
        <ul className="space-y-2">
          {docs.map((x) => (
            <li key={x.id} className="flex items-center justify-between gap-2 rounded-lg bg-surface-alt px-3 py-2 text-sm">
              <span className="min-w-0"><b className="font-mono text-xs">{x.number}</b><span className="block truncate text-[11px] text-muted">{fmtDate(x.date)}{x.detail && ` · ${x.detail}`}</span></span>
              <b className="shrink-0 tabular-nums">{amount(x.amount)}</b>
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

// ---------------------------------------------------------------------------

function PartnerPicker({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const partners = usePartners();
  return (
    <SelectInput value={value} onChange={(e) => onChange(e.target.value)} placeholder="اختر الشريك"
      options={(partners.data ?? []).map((p) => ({ value: p.id, label: `${p.name} — رصيد ${amount(p.balance)}` }))} />
  );
}

/** سند قبض من شريك: يوزَّع على أقدم طلبياته المفتوحة تلقائياً (FIFO) أو على طلبية بعينها. */
export function ReceiptModal({ open, onClose, partnerId: initial, order }: { open: boolean; onClose: () => void; partnerId?: string; order?: OrderDetail }) {
  const [partnerId, setPartnerId] = useState(initial ?? "");
  const [value, setValue] = useState(order ? String(order.balance) : "");
  const [method, setMethod] = useState("BankTransfer");
  const [reference, setReference] = useState("");
  const [key, setKey] = useState(newKey);
  const pid = order?.partnerId ?? partnerId;
  const save = useAction({
    run: () => distributionApi.receipt(key, {
      partnerId: pid, amount: Number(value), method, reference: reference || undefined,
      allocations: order ? [{ orderId: order.id, amount: Number(value) }] : undefined,
    }),
    success: () => ["سُجل سند القبض", order ? `على ${order.number}` : "وُزّع على أقدم الطلبيات المفتوحة"],
    failure: "تعذر التسجيل",
    invalidate: [["dist"]],
    onSuccess: () => {
      setValue("");
      setReference("");
      setKey(newKey());
      onClose();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title={order ? `تحصيل ${order.number}` : "سند قبض من شريك"} submitLabel="تسجيل"
      submitting={save.isPending} canSubmit={!(!pid || !(Number(value) > 0))} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        {!order && <Field label="الشريك" required><PartnerPicker value={partnerId} onChange={setPartnerId} /></Field>}
        {order && <p className="rounded-lg bg-surface-alt p-3 text-sm">رصيد الطلبية <b className="tabular-nums">{amount(order.balance)}</b> · تستحق {fmtDate(order.dueDate)}</p>}
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label="المبلغ" required hint={order ? undefined : "يُوزَّع على أقدم الطلبيات المفتوحة"}><TextInput type="number" value={value} onChange={(e) => setValue(e.target.value)} /></Field>
          <Field label="طريقة الدفع"><SelectInput value={method} onChange={(e) => setMethod(e.target.value)} options={Object.entries(methodLabel).map(([v, l]) => ({ value: v, label: l }))} /></Field>
        </div>
        <Field label="المرجع (رقم الحوالة/الشيك)"><TextInput value={reference} onChange={(e) => setReference(e.target.value)} /></Field>
        <p className="text-xs text-muted">عند التحصيل تُصحَّح تكلفة الائتمان بمدة الدين الفعلية بدل الأجل (FR-24): التأخر يزيدها، والسداد المبكر يوفّرها.</p>
      </div>
    </FormModal>
  );
}

function ReturnModal({ open, onClose, order }: { open: boolean; onClose: () => void; order: OrderDetail }) {
  const [qty, setQty] = useState<Record<string, number>>({});
  const [sound, setSound] = useState<Record<string, boolean>>({});
  const [reason, setReason] = useState("");
  const [key, setKey] = useState(newKey);
  const lines = order.lines.filter((l) => (qty[l.productId] ?? 0) > 0);
  const save = useAction({
    run: () => distributionApi.return(key, { orderId: order.id, reason, lines: lines.map((l) => ({ productId: l.productId, quantity: qty[l.productId]!, sound: sound[l.productId] ?? false })) }),
    success: () => ["سُجل المرتجع", "السليم عاد إلى المستودع، وعُكست قيمته من الربحية بقيم الطلبية الأصلية"],
    failure: "تعذر التسجيل",
    invalidate: [["dist"]],
    onSuccess: () => {
      setQty({});
      setSound({});
      setReason("");
      setKey(newKey());
      onClose();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} size="lg" title={`مرتجع من ${order.number}`}
      submitLabel="تسجيل المرتجع" submitting={save.isPending} canSubmit={!(lines.length === 0 || !reason.trim())} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <table className="w-full text-sm">
          <thead className="text-xs text-muted"><tr><th className="p-2 text-start font-medium">الصنف</th><th className="p-2 text-end font-medium">المتاح للإرجاع</th><th className="p-2 text-center font-medium">الكمية</th><th className="p-2 text-center font-medium">سليم (يعود للمستودع)</th></tr></thead>
          <tbody>
            {order.lines.map((l) => {
              const left = l.quantity - l.returnedQuantity;
              return (
                <tr key={l.productId} className="border-t border-line">
                  <td className="p-2">{l.name}</td>
                  <td className="p-2 text-end tabular-nums">{fmtNumber(left, 0)}</td>
                  <td className="p-2"><TextInput type="number" className="!w-24 mx-auto text-center" value={qty[l.productId] || ""} onChange={(e) => setQty((q) => ({ ...q, [l.productId]: Math.min(left, Math.max(0, Number(e.target.value))) }))} aria-label={`كمية ${l.name}`} /></td>
                  <td className="p-2 text-center"><input type="checkbox" className="size-4 accent-primary" checked={sound[l.productId] ?? false} onChange={(e) => setSound((s) => ({ ...s, [l.productId]: e.target.checked }))} aria-label={`سليم ${l.name}`} /></td>
                </tr>
              );
            })}
          </tbody>
        </table>
        <Field label="السبب" required><TextInput value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: تلف أثناء التخزين لدى الشريك" /></Field>
      </div>
    </FormModal>
  );
}

/** شحنة نقل لطلبية أو أكثر لشريك: تكلفتها تُحمَّل على الطلبيات التي نقلتها (الجدول 3-5). */
export function ShipmentModal({ open, onClose, partnerId: initial, orderIds }: { open: boolean; onClose: () => void; partnerId?: string; orderIds?: string[] }) {
  const [partnerId, setPartnerId] = useState(initial ?? "");
  const [selected, setSelected] = useState<string[]>(orderIds ?? []);
  const [carrier, setCarrier] = useState("");
  const [cost, setCost] = useState("");
  const [date, setDate] = useState(toIso(new Date()));
  const [notes, setNotes] = useState("");
  const [key, setKey] = useState(newKey);
  const candidates = useQuery({
    queryKey: ["dist", "orders", "ship", partnerId],
    queryFn: () => distributionApi.orders({ page: 1, pageSize: 30, partnerId, status: "Posted" }),
    enabled: open && !!partnerId && !orderIds,
  });
  const save = useAction({
    run: () => distributionApi.shipment(key, { orderIds: selected, date, carrier, cost: Number(cost), notes: notes || undefined }),
    success: () => ["سُجلت الشحنة", "حُمّلت تكلفتها على الطلبيات المنقولة"],
    failure: "تعذر التسجيل",
    invalidate: [["dist"]],
    onSuccess: () => {
      setCarrier("");
      setCost("");
      setNotes("");
      setKey(newKey());
      if (!orderIds) setSelected([]);
      onClose();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title="تسجيل شحنة" submitLabel="تسجيل"
      submitting={save.isPending} canSubmit={!(selected.length === 0 || !carrier.trim() || !(Number(cost) > 0))} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        {!orderIds && (
          <>
            <Field label="الشريك" required><PartnerPicker value={partnerId} onChange={(id) => { setPartnerId(id); setSelected([]); }} /></Field>
            {partnerId && (
              <div className="max-h-48 space-y-1 overflow-y-auto rounded-lg ring-1 ring-line p-2">
                {(candidates.data?.items ?? []).map((o) => (
                  <label key={o.id} className="flex cursor-pointer items-center gap-2 rounded-md px-2 py-1.5 text-sm hover:bg-surface-alt">
                    <input type="checkbox" className="size-4 accent-primary" checked={selected.includes(o.id)} onChange={(e) => setSelected((s) => (e.target.checked ? [...s, o.id] : s.filter((x) => x !== o.id)))} />
                    <span className="font-mono text-xs">{o.number}</span><span className="text-xs text-muted">{fmtDate(o.orderDate)}</span><b className="ms-auto tabular-nums">{amount(o.total)}</b>
                  </label>
                ))}
                {candidates.data?.items.length === 0 && <p className="p-2 text-sm text-faint">لا طلبيات مرحّلة لهذا الشريك.</p>}
              </div>
            )}
          </>
        )}
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label="الناقل" required><TextInput value={carrier} onChange={(e) => setCarrier(e.target.value)} placeholder="شركة النقل" /></Field>
          <Field label="التكلفة" required><TextInput type="number" value={cost} onChange={(e) => setCost(e.target.value)} /></Field>
        </div>
        <Field label="التاريخ"><DateInput value={date} max={toIso(new Date())} onChange={(e) => setDate(e.target.value)} /></Field>
        <Field label="ملاحظات"><TextInput value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
      </div>
    </FormModal>
  );
}

/** حملة ترويجية في منطقة الشريك: تكلفتها تُوزَّع على أيامها في ربحيته (الجدول 3-5). */
function CampaignModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const today = toIso(new Date());
  const [partnerId, setPartnerId] = useState("");
  const [name, setName] = useState("");
  const [start, setStart] = useState(today);
  const [end, setEnd] = useState(toIso(new Date(Date.now() + 13 * 864e5)));
  const [cost, setCost] = useState("");
  const [description, setDescription] = useState("");
  const [key, setKey] = useState(newKey);
  const days = Math.max(1, Math.round((new Date(end).getTime() - new Date(start).getTime()) / 864e5) + 1);
  const save = useAction({
    run: () => distributionApi.campaign(key, { partnerId, name, start, end, cost: Number(cost), description: description || undefined }),
    success: () => ["سُجلت الحملة", `تُحمَّل ${amount(Number(cost) / days)} يومياً على ربحية الشريك`],
    failure: "تعذر التسجيل",
    invalidate: [["dist"]],
    onSuccess: () => {
      setName("");
      setCost("");
      setDescription("");
      setKey(newKey());
      onClose();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title="حملة ترويجية" submitLabel="تسجيل"
      submitting={save.isPending} canSubmit={!(!partnerId || !name.trim() || !(Number(cost) > 0) || end < start)} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        <Field label="الشريك" required><PartnerPicker value={partnerId} onChange={setPartnerId} /></Field>
        <Field label="اسم الحملة" required><TextInput value={name} onChange={(e) => setName(e.target.value)} placeholder="مثل: عرض رفوف في الأسواق" /></Field>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <Field label="من" required><DateInput value={start} onChange={(e) => setStart(e.target.value)} /></Field>
          <Field label="إلى" required><DateInput value={end} min={start} onChange={(e) => setEnd(e.target.value)} /></Field>
          <Field label="التكلفة" required hint={Number(cost) > 0 ? `${amount(Number(cost) / days)} يومياً × ${days}` : undefined}><TextInput type="number" value={cost} onChange={(e) => setCost(e.target.value)} /></Field>
        </div>
        <Field label="الوصف"><TextArea value={description} onChange={(e) => setDescription(e.target.value)} /></Field>
      </div>
    </FormModal>
  );
}

// ---------------------------------------------------------------------------

type DocTab = "receipts" | "returns" | "shipments" | "campaigns";
type DocRow = { tab: "receipts"; row: ReceiptRow } | { tab: "returns"; row: ReturnRow } | { tab: "shipments"; row: ShipmentRow } | { tab: "campaigns"; row: CampaignRow };

const campaignState: Record<string, StatusInfo> = { Active: { label: "جارية", tone: "green" }, Planned: { label: "مخططة", tone: "blue" }, Ended: { label: "انتهت", tone: "slate" } };
const docNumber = (n: string) => <b dir="ltr" className="font-mono text-xs">{n}</b>;
const shortDate = (d: string) => fmtDate(d, { day: "numeric", month: "short" });

const receiptColumns: Column<ReceiptRow>[] = [
  { key: "number", header: "السند", value: (r) => r.number, render: (r) => docNumber(r.number) },
  { key: "partner", header: "الشريك", value: (r) => r.partnerName, render: (r) => <b>{r.partnerName}</b> },
  { key: "date", header: "التاريخ", value: (r) => r.date, render: (r) => <span className="whitespace-nowrap">{fmtDate(r.date)}</span> },
  { key: "method", header: "الطريقة", value: (r) => methodLabel[r.method] ?? r.method, render: (r) => methodLabel[r.method] ?? r.method },
  { key: "reference", header: "المرجع", value: (r) => r.reference, hidden: true, mobile: false, render: (r) => <span className="font-mono text-xs text-muted">{r.reference}</span> },
  { key: "orders", header: "على الطلبيات", value: (r) => r.orders, hidden: true, mobile: false, render: (r) => <span className="font-mono text-xs text-muted">{r.orders}</span> },
  { key: "by", header: "سجّله", value: (r) => r.recordedByName, hidden: true, mobile: false, render: (r) => r.recordedByName },
  { key: "amount", header: "المبلغ", value: (r) => r.amount, render: (r) => <b className="tabular-nums text-success">{amount(r.amount)}</b> },
];

const returnColumns: Column<ReturnRow>[] = [
  { key: "number", header: "المرتجع", value: (r) => r.number, render: (r) => docNumber(r.number) },
  { key: "partner", header: "الشريك", value: (r) => r.partnerName, render: (r) => <b>{r.partnerName}</b> },
  { key: "order", header: "الطلبية", value: (r) => r.orderNumber, mobile: false, render: (r) => <span dir="ltr" className="font-mono text-xs text-muted">{r.orderNumber}</span> },
  { key: "date", header: "التاريخ", value: (r) => r.date, render: (r) => <span className="whitespace-nowrap">{fmtDate(r.date)}</span> },
  { key: "reason", header: "السبب", value: (r) => r.reason, mobile: false, render: (r) => <span className="line-clamp-1 max-w-xs text-sm text-muted" title={r.reason}>{r.reason}</span> },
  { key: "lines", header: "الأصناف", value: (r) => r.lines, hidden: true, render: (r) => <span className="tabular-nums">{r.lines} <span className="text-xs text-muted">({r.soundLines} سليم)</span></span> },
  { key: "total", header: "القيمة", value: (r) => r.total, render: (r) => <b className="tabular-nums text-danger">{amount(r.total)}</b> },
];

const shipmentColumns: Column<ShipmentRow>[] = [
  { key: "number", header: "الشحنة", value: (s) => s.number, render: (s) => docNumber(s.number) },
  { key: "partner", header: "الشريك", value: (s) => s.partnerName, render: (s) => <b>{s.partnerName}</b> },
  { key: "date", header: "التاريخ", value: (s) => s.date, render: (s) => <span className="whitespace-nowrap">{fmtDate(s.date)}</span> },
  { key: "carrier", header: "الناقل", value: (s) => s.carrier, render: (s) => s.carrier },
  { key: "orders", header: "الطلبيات", value: (s) => s.orderNumbers, mobile: false, render: (s) => <span className="line-clamp-1 max-w-xs font-mono text-xs text-muted" title={s.orderNumbers}>{s.orderNumbers}</span> },
  { key: "notes", header: "ملاحظات", value: (s) => s.notes, hidden: true, mobile: false, render: (s) => <span className="text-xs text-muted">{s.notes}</span> },
  { key: "cost", header: "التكلفة", value: (s) => s.cost, render: (s) => <b className="tabular-nums">{amount(s.cost)}</b> },
];

const campaignColumns: Column<CampaignRow>[] = [
  { key: "name", header: "الحملة", value: (c) => c.name, render: (c) => <span><b>{c.name}</b><span dir="ltr" className="block font-mono text-[11px] text-muted">{c.number}</span></span> },
  { key: "partner", header: "الشريك", value: (c) => c.partnerName, render: (c) => c.partnerName },
  { key: "period", header: "المدة", value: (c) => c.start, mobile: false, render: (c) => <span className="whitespace-nowrap text-xs">{shortDate(c.start)} ← {shortDate(c.end)} <span className="text-muted">({c.days} يوماً)</span></span> },
  { key: "state", header: "الحالة", value: (c) => campaignState[c.state]?.label ?? c.state, render: (c) => <StatusBadge map={campaignState} value={c.state} /> },
  { key: "daily", header: "اليومي", value: (c) => c.cost / Math.max(1, c.days), hidden: true, render: (c) => <span className="tabular-nums text-muted">{amount(c.cost / Math.max(1, c.days))}</span> },
  { key: "cost", header: "التكلفة", value: (c) => c.cost, render: (c) => <b className="tabular-nums">{amount(c.cost)}</b> },
];

const sum = <T,>(rows: T[], pick: (r: T) => number) => rows.reduce((n, r) => n + pick(r), 0);

/**
 * جدول مستندات بترقيم وبحث محليين: الخادم يعيد مستندات القناة كاملة (للشريك المختار)، فيُقسَّم العرض إلى صفحات
 * من 20 بدل سرد العشرات دفعة واحدة، ويبحث في الرقم والشريك والمرجع دون رحلة للخادم.
 */
function DocTable<T extends { id: string }>({ rows, columns, text, placeholder, exportName, emptyText, onOpen, filters }: {
  rows: T[]; columns: Column<T>[]; text: (row: T) => string; placeholder: string; exportName: string; emptyText: string; onOpen: (row: T) => void; filters?: ReactNode;
}) {
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = search.trim();
  const shown = q ? rows.filter((r) => text(r).includes(q)) : rows;
  const pages = Math.max(1, Math.ceil(shown.length / 20));
  const current = Math.min(page, pages);
  return (
    <DataTable columns={columns} rows={shown.slice((current - 1) * 20, current * 20)} rowKey={(r) => r.id} total={shown.length} page={current} pageSize={20}
      onPageChange={setPage} onRowOpen={onOpen} exportName={exportName} emptyText={q ? "لا نتائج مطابقة." : emptyText} quickSearch={false}
      filters={<>
        <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder={placeholder} /></div>
        {filters}
      </>} />
  );
}

/**
 * مستندات القناة (FR-15): التحصيل والمرتجعات والشحنات والحملات. البطاقات العليا ملخص كل نوع وهي نفسها مبدّل العرض،
 * ثم جدول النوع المختار بترقيم وبحث، والتفصيل في لوحة جانبية عند النقر. كل مستند يُحمَّل على ربحية الشريك لحظة تسجيله.
 */
export function ChannelDocumentsScreen({ params }: { params?: Record<string, string> }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const [tab, setTab] = useState<DocTab>((params?.tab as DocTab) ?? "receipts");
  const [partnerId, setPartnerId] = useState(params?.partnerId ?? "");
  const [method, setMethod] = useState("");
  const [state, setState] = useState("");
  const [selected, setSelected] = useState<DocRow | null>(null);
  const [modal, setModal] = useState<"" | "receipt" | "shipment" | "campaign">("");
  const docs = useQuery({ queryKey: ["dist", "documents", partnerId], queryFn: () => distributionApi.documents(partnerId || undefined) });
  const partners = usePartners();
  const d = docs.data;
  const manage = can(user, Permissions.distribution.manage);
  const partnerName = (partners.data ?? []).find((p) => p.id === partnerId)?.name;

  const partnerFilter = (extra?: ReactNode, extraActive = 0, clearExtra?: () => void) => (
    <FilterMenu active={(partnerId ? 1 : 0) + extraActive} onClear={() => { setPartnerId(""); clearExtra?.(); }}>
      <Field label="الشريك">
        <SelectInput value={partnerId} onChange={(e) => setPartnerId(e.target.value)} placeholder="كل الشركاء"
          options={(partners.data ?? []).map((p) => ({ value: p.id, label: `${p.name} (${kindInfo[p.kind].label})` }))} />
      </Field>
      {extra}
    </FilterMenu>
  );

  const cards: { key: DocTab; label: string; icon: ReactNode; value: number; hint: string; tone: "success" | "danger" | "info" | "warning" }[] = d ? [
    { key: "receipts", label: "المحصَّل", icon: <Wallet className="size-5" />, value: sum(d.receipts, (r) => r.amount), hint: `${d.receipts.length} سند قبض`, tone: "success" },
    { key: "returns", label: "المرتجعات", icon: <Undo2 className="size-5" />, value: sum(d.returns, (r) => r.total), hint: `${d.returns.length} مرتجع · تُخصم من المبيعات`, tone: "danger" },
    { key: "shipments", label: "تكلفة الشحن", icon: <Truck className="size-5" />, value: sum(d.shipments, (s) => s.cost), hint: `${d.shipments.length} شحنة`, tone: "info" },
    { key: "campaigns", label: "تكلفة الحملات", icon: <Megaphone className="size-5" />, value: sum(d.campaigns, (c) => c.cost), hint: `${d.campaigns.length} حملة · ${d.campaigns.filter((c) => c.state === "Active").length} جارية`, tone: "warning" },
  ] : [];

  const campaigns = d ? d.campaigns.filter((c) => !state || c.state === state) : [];
  const receipts = d ? d.receipts.filter((r) => !method || r.method === method) : [];

  return (
    <section className="space-y-4">
      <PageHeader title="مستندات القناة" breadcrumb={["الموزعون والوكلاء", "المستندات"]} icon={<ReceiptText className="size-5" />}
        subtitle={partnerName ? `مستندات ${partnerName} — كلها محمّلة على ربحيته` : "التحصيل والمرتجعات والشحنات والحملات — كلها تُحمَّل على ربحية الشريك لحظة تسجيلها"}
        actions={manage && <>
          <Button variant="primary" icon={<Wallet className="size-4" />} onClick={() => setModal("receipt")}>سند قبض</Button>
          <Button icon={<Truck className="size-4" />} onClick={() => setModal("shipment")}>شحنة</Button>
          <Button icon={<Megaphone className="size-4" />} onClick={() => setModal("campaign")}>حملة</Button>
        </>} />

      {docs.isPending ? <Skeleton className="h-72 !rounded-xl" /> : !d ? (
        <Card><EmptyState icon={<ReceiptText className="size-6" />} title="تعذر تحميل المستندات" description={docs.error ? errorMessage(docs.error) : undefined} /></Card>
      ) : (
        <>
          <div role="tablist" aria-label="نوع المستند" className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            {cards.map((c) => (
              <StatCard key={c.key} label={c.label} value={compact(c.value)} hint={c.hint} icon={c.icon} tone={c.tone} onClick={() => setTab(c.key)}
                className={tab === c.key ? "!ring-2 !ring-primary" : "opacity-80 hover:opacity-100"} />
            ))}
          </div>

          {tab === "receipts" && (
            <DocTable key="receipts" rows={receipts} columns={receiptColumns} exportName="channel-receipts" emptyText="لا سندات قبض." placeholder="رقم السند أو الشريك أو المرجع…"
              text={(r) => `${r.number} ${r.partnerName} ${r.reference ?? ""} ${r.orders}`} onOpen={(row) => setSelected({ tab: "receipts", row })}
              filters={partnerFilter(
                <Field label="طريقة الدفع"><SelectInput value={method} onChange={(e) => setMethod(e.target.value)} placeholder="كل الطرق" options={Object.entries(methodLabel).map(([v, l]) => ({ value: v, label: l }))} /></Field>,
                method ? 1 : 0, () => setMethod(""))} />
          )}
          {tab === "returns" && (
            <DocTable key="returns" rows={d.returns} columns={returnColumns} exportName="channel-returns" emptyText="لا مرتجعات." placeholder="رقم المرتجع أو الطلبية أو الشريك…"
              text={(r) => `${r.number} ${r.orderNumber} ${r.partnerName} ${r.reason}`} onOpen={(row) => setSelected({ tab: "returns", row })} filters={partnerFilter()} />
          )}
          {tab === "shipments" && (
            <DocTable key="shipments" rows={d.shipments} columns={shipmentColumns} exportName="channel-shipments" emptyText="لا شحنات." placeholder="رقم الشحنة أو الناقل أو الطلبية…"
              text={(s) => `${s.number} ${s.partnerName} ${s.carrier} ${s.orderNumbers}`} onOpen={(row) => setSelected({ tab: "shipments", row })} filters={partnerFilter()} />
          )}
          {tab === "campaigns" && (
            <DocTable key="campaigns" rows={campaigns} columns={campaignColumns} exportName="channel-campaigns" emptyText="لا حملات." placeholder="اسم الحملة أو الشريك…"
              text={(c) => `${c.name} ${c.number} ${c.partnerName}`} onOpen={(row) => setSelected({ tab: "campaigns", row })}
              filters={<>
                <Segmented aria-label="حالة الحملة" value={state} onChange={setState}
                  options={[{ value: "", label: "الكل" }, { value: "Active", label: "جارية" }, { value: "Planned", label: "مخططة" }, { value: "Ended", label: "انتهت" }]} />
                {partnerFilter()}
              </>} />
          )}
        </>
      )}

      <DocumentDrawer doc={selected} onClose={() => setSelected(null)}
        openOrder={(id, number) => open({ key: `dist.order:${id}`, screen: "dist.order", title: number, params: { id } })}
        openAccount={(id, name) => open({ key: `dist.account:${id}`, screen: "dist.account", title: `حساب ${name}`, params: { partnerId: id } })} />
      <ReceiptModal open={modal === "receipt"} onClose={() => setModal("")} partnerId={partnerId || undefined} />
      <ShipmentModal open={modal === "shipment"} onClose={() => setModal("")} partnerId={partnerId || undefined} />
      <CampaignModal open={modal === "campaign"} onClose={() => setModal("")} />
    </section>
  );
}

/** تفصيل المستند: المبلغ أولاً، ثم بياناته، ثم الانتقال إلى الطلبية أو كشف حساب الشريك. */
function DocumentDrawer({ doc, onClose, openOrder, openAccount }: {
  doc: DocRow | null; onClose: () => void; openOrder: (id: string, number: string) => void; openAccount: (partnerId: string, name: string) => void;
}) {
  const head = !doc ? null
    : doc.tab === "receipts" ? { title: `سند قبض ${doc.row.number}`, label: "المبلغ المحصَّل", value: doc.row.amount, tone: "text-success" }
    : doc.tab === "returns" ? { title: `مرتجع ${doc.row.number}`, label: "قيمة المرتجع", value: doc.row.total, tone: "text-danger" }
    : doc.tab === "shipments" ? { title: `شحنة ${doc.row.number}`, label: "تكلفة الشحن على الشريك", value: doc.row.cost, tone: "text-fg" }
    : { title: doc.row.name, label: "تكلفة الحملة على الشريك", value: doc.row.cost, tone: "text-fg" };

  return (
    <Drawer open={!!doc} onClose={onClose} title={head?.title ?? ""} subtitle={doc?.row.partnerName}
      footer={doc && <Button icon={<FileText className="size-4" />} onClick={() => openAccount(doc.row.partnerId, doc.row.partnerName)}>كشف حساب الشريك</Button>}>
      {doc && head && (
        <div className="space-y-5">
          <div className="rounded-xl bg-surface-alt p-4">
            <p className="text-xs text-muted">{head.label}</p>
            <p className={`mt-1 text-2xl font-bold tabular-nums ${head.tone}`}>{amount(head.value)}</p>
          </div>
          {doc.tab === "receipts" && (
            <DetailList items={[
              { label: "التاريخ", value: fmtDate(doc.row.date) },
              { label: "طريقة الدفع", value: methodLabel[doc.row.method] ?? doc.row.method },
              { label: "المرجع", value: doc.row.reference, mono: true },
              { label: "سجّله", value: doc.row.recordedByName },
              { label: "سُدِّد على الطلبيات", value: doc.row.orders, wide: true, hint: "يُوزَّع المبلغ على أقدم الطلبيات المستحقة أولاً" },
            ]} />
          )}
          {doc.tab === "returns" && (
            <DetailList items={[
              { label: "التاريخ", value: fmtDate(doc.row.date) },
              { label: "الطلبية الأصلية", value: <button type="button" onClick={() => openOrder(doc.row.orderId, doc.row.orderNumber)} className="font-mono text-[13px] text-primary hover:underline">{doc.row.orderNumber}</button> },
              { label: "الأصناف", value: `${doc.row.lines} صنف`, hint: `${doc.row.soundLines} سليم يعود للمخزون، والبقية تالف يُحمَّل كخسارة` },
              { label: "السبب", value: doc.row.reason, wide: true },
            ]} />
          )}
          {doc.tab === "shipments" && (
            <DetailList items={[
              { label: "التاريخ", value: fmtDate(doc.row.date) },
              { label: "الناقل", value: doc.row.carrier },
              { label: "الطلبيات المشحونة", value: doc.row.orderNumbers, wide: true, mono: true },
              { label: "ملاحظات", value: doc.row.notes, wide: true },
            ]} />
          )}
          {doc.tab === "campaigns" && (
            <DetailList items={[
              { label: "رقم الحملة", value: doc.row.number, mono: true },
              { label: "الحالة", value: <StatusBadge map={campaignState} value={doc.row.state} /> },
              { label: "المدة", value: `${fmtDate(doc.row.start)} ← ${fmtDate(doc.row.end)}`, hint: `${doc.row.days} يوماً` },
              { label: "التكلفة اليومية", value: amount(doc.row.cost / Math.max(1, doc.row.days)), hint: "تُوزَّع على أيام الحملة في ربحية الشريك" },
              { label: "الوصف", value: doc.row.description, wide: true },
            ]} />
          )}
        </div>
      )}
    </Drawer>
  );
}

// ---------------------------------------------------------------------------

/** كشف حساب الشريك: الحركة برصيد جارٍ، وأعمار الدين، ومتوسط أيام السداد، والائتمان المتاح، وتنبيهات العقد. */
export function PartnerAccountScreen({ params }: { params?: Record<string, string> }) {
  const partnerId = params?.partnerId ?? "";
  const { user } = useAuth();
  const { open } = useWorkspace();
  const account = useQuery({ queryKey: ["dist", "account", partnerId], queryFn: () => distributionApi.account(partnerId), enabled: !!partnerId });
  const [paying, setPaying] = useState(false);
  const a = account.data;

  if (account.isPending) return <Skeleton className="h-96 !rounded-2xl" />;
  if (!a) return <EmptyState icon={<FileText className="size-6" />} title="تعذر تحميل الحساب" description={account.error ? errorMessage(account.error) : undefined} />;
  const agingMax = Math.max(...a.aging.map((x) => x.amount), 1);

  return (
    <section className="space-y-5">
      <PageHeader title={`كشف حساب ${a.name}`} breadcrumb={["الموزعون والوكلاء", "كشف الحساب"]} icon={<FileText className="size-5" />}
        subtitle={<span className="flex flex-wrap items-center gap-2"><Badge tone={kindInfo[a.kind].tone}>{kindInfo[a.kind].label}</Badge>{a.code} · خصم تجاري {fmtNumber(a.tradeDiscountPercent, 1)}% · أجل {a.termDays} يوماً</span>}
        actions={<>
          {can(user, Permissions.distribution.manage) && a.balance > 0 && <Button variant="primary" icon={<Wallet className="size-4" />} onClick={() => setPaying(true)}>سند قبض</Button>}
          {can(user, Permissions.profitability.read) && <Button icon={<TrendingUp className="size-4" />} onClick={() => open({ key: `profit.operations:${a.partnerId}`, screen: "profit.operations", title: `ربحية ${a.name}`, params: { partnerId: a.partnerId } })}>ربحيته</Button>}
        </>} />

      {a.warnings.length > 0 && (
        <ul className="space-y-1.5">{a.warnings.map((w) => <li key={w} className="flex items-center gap-2 rounded-lg bg-warning-soft p-2.5 text-sm text-warning"><AlertTriangle className="size-4 shrink-0" />{w}</li>)}</ul>
      )}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <StatCard label="الرصيد" value={compact(a.balance)} hint={amount(a.balance)} icon={<Scale className="size-5" />} />
        <StatCard label="المتأخر عن الأجل" value={compact(a.overdue)} hint={amount(a.overdue)} tone="danger" icon={<AlertTriangle className="size-5" />} />
        <StatCard label="الحد الائتماني" value={a.creditLimit ? compact(a.creditLimit) : "بلا حد"} hint={a.creditLimit ? amount(a.creditLimit) : undefined} tone="info" icon={<CircleDollarSign className="size-5" />} />
        <StatCard label="المتاح" value={a.creditLimit ? compact(a.available) : "—"} hint={a.creditLimit ? (a.available < 0 ? `تجاوز الحد بـ ${amount(-a.available)}` : amount(a.available)) : undefined} tone={a.available < 0 ? "danger" : "success"} icon={<Wallet className="size-5" />} />
        <StatCard label="متوسط أيام السداد" value={`${fmtNumber(a.averageDaysToPay, 0)} يوماً`} tone={a.averageDaysToPay > a.termDays ? "warning" : "success"} icon={<CalendarRange className="size-5" />}
          hint={a.averageDaysToPay > a.termDays ? `يتأخر ${fmtNumber(a.averageDaysToPay - a.termDays, 0)} يوماً عن الأجل` : "ضمن الأجل"} />
      </div>

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1fr_2fr]">
        <Card>
          <h3 className="mb-3 font-bold">أعمار الدين</h3>
          <ul className="space-y-2.5">
            {a.aging.map((x) => (
              <li key={x.key}>
                <div className="mb-1 flex justify-between text-xs"><span>{x.label}</span><b className="tabular-nums">{amount(x.amount)}</b></div>
                <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className={`h-full rounded-full ${x.key === "current" ? "bg-success" : "bg-danger"}`} style={{ width: `${(x.amount / agingMax) * 100}%` }} /></div>
              </li>
            ))}
          </ul>
          <h3 className="mb-2 mt-5 font-bold">الطلبيات المفتوحة ({a.openOrders.length})</h3>
          <ul className="space-y-1.5">
            {a.openOrders.map((o) => (
              <li key={o.id}>
                <button onClick={() => open({ key: `dist.order:${o.id}`, screen: "dist.order", title: o.number ?? "طلبية", params: { id: o.id } })}
                  className="flex w-full items-center justify-between gap-2 rounded-lg bg-surface-alt px-3 py-2 text-sm hover:bg-primary-soft/50">
                  <span><b className="font-mono text-xs">{o.number}</b><span className={`block text-[11px] ${o.overdue ? "text-danger" : "text-muted"}`}>يستحق {fmtDate(o.dueDate)}</span></span>
                  <b className="tabular-nums">{amount(o.balance)}</b>
                </button>
              </li>
            ))}
          </ul>
        </Card>
        <Card padded={false}>
          <h3 className="border-b border-line p-4 font-bold">الحركة</h3>
          <div className="max-h-[32rem] overflow-y-auto">
            <table className="w-full text-sm">
              <thead className="sticky top-0 bg-surface-alt text-xs text-muted"><tr>
                <th className="p-3 text-start font-medium">التاريخ</th><th className="p-3 text-start font-medium">المستند</th><th className="p-3 text-start font-medium">البيان</th>
                <th className="p-3 text-end font-medium">مدين</th><th className="p-3 text-end font-medium">دائن</th><th className="p-3 text-end font-medium">الرصيد</th>
              </tr></thead>
              <tbody>
                {a.statement.map((l, i) => (
                  <tr key={`${l.documentId}-${i}`} className="border-t border-line">
                    <td className="p-3 text-xs">{fmtDate(l.date)}</td>
                    <td className="p-3 font-mono text-xs">{l.number}</td>
                    <td className="p-3 text-xs text-muted">{l.description}</td>
                    <td className="p-3 text-end tabular-nums">{l.debit ? amount(l.debit) : ""}</td>
                    <td className="p-3 text-end tabular-nums text-success">{l.credit ? amount(l.credit) : ""}</td>
                    <td className="p-3 text-end font-bold tabular-nums">{amount(l.balance)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {a.statement.length === 0 && <p className="p-8 text-center text-sm text-faint">لا حركة.</p>}
          </div>
        </Card>
      </div>
      <ReceiptModal open={paying} onClose={() => setPaying(false)} partnerId={a.partnerId} />
    </section>
  );
}

