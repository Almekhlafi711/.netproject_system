import { useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  AlertOctagon, ArrowUpDown, Calculator, CheckCheck, CircleDollarSign, ExternalLink, FileSearch, History, ListTree, Plus, ReceiptText, Scale, SlidersHorizontal, Sparkles,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, fmtNumber, fmtRelative, toIso } from "../../lib/format";
import { useWorkspace } from "../../workspace/workspace";
import { MiniStat } from "../../components/ui/detail";
import { confirmAction } from "../../components/ui/confirm";
import { forEachLimit } from "../../lib/pool";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { SignedBarChart, WaterfallChart } from "../../components/ui/charts";
import { DataTable, type Column } from "../../components/ui/data-table";
import { DateInput } from "../../components/ui/date-picker";
import { Badge, Field, SearchInput, TextInput, StatusBadge } from "../../components/ui/fields";
import { Segmented } from "../../components/ui/segmented";
import { Drawer, Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import {
  amount, channelInfo, compact, dimensionInfo, filterOf, natureInfo, pct, profitApi, profitChain, sourceInfo,
  type CostParameter, type Dimension, type Filter, type OperationRow, type RankRow,
} from "./profit-api";
import { MarginPill, OperatingCostBars, PeriodPicker, periodText, StatementTable, usePeriod } from "./profit-common";
import { RankShift } from "./profit-dashboard";

const dimensions: Dimension[] = ["Team", "Territory", "Rep", "Customer", "Product", "Category", "Branch", "Channel", "Partner", "Center"];

/** التفصيل الطبيعي لكل بُعد: الفريق إلى مناديبه، والمنطقة إلى عملائها، والمندوب إلى عملائه، والعميل إلى أصنافه، والقناة إلى مراكزها... */
function drillOf(dimension: Dimension, row: RankRow): Dimension {
  if (dimension === "Center") return row.kind && row.kind !== "Direct" ? "Product" : "Customer";
  const map: Record<Dimension, Dimension> = {
    Team: "Rep", Territory: "Customer", Rep: "Customer", Customer: "Product", Product: "Customer", Category: "Product", Branch: "Team",
    Channel: "Center", Partner: "Product", Center: "Customer",
  };
  return map[dimension];
}

type SortKey = "netProfit" | "netSales" | "grossProfit" | "costToServe" | "netMargin";

/**
 * تحليل الربحية حسب البُعد (FR-25): الفرق، المناطق، المناديب، العملاء، الأصناف، الفئات، الفروع.
 * لكل صف: صافي المبيعات، ومجمل الربح، والتكاليف التشغيلية، وصافي الربح وهامشه، وترتيبه في المبيعات مقابل الربح.
 * مجموع الصفوف يطابق إجمالي الشركة (يُعرض التحقق صراحة)، والنقر على صف يفتح سلسلته الكاملة وتفصيله.
 */
export function ProfitAnalysisScreen({ params }: { params?: Record<string, string> }) {
  const [dimension, setDimension] = useState<Dimension>((params?.dimension as Dimension) ?? "Team");
  const period = usePeriod(30);
  const [search, setSearch] = useState("");
  const [sort, setSort] = useState<{ key: SortKey; dir: 1 | -1 }>({ key: "netProfit", dir: -1 });
  const [selected, setSelected] = useState<RankRow | null>(null);
  const f: Filter = { from: period.from, to: period.to };
  const ranking = useQuery({ queryKey: ["profit", "ranking", dimension, f], queryFn: () => profitApi.ranking(dimension, f), placeholderData: (p) => p });
  const r = ranking.data;

  const rows = useMemo(() => {
    const list = (r?.rows ?? []).filter((x) => !search || x.name.includes(search));
    return [...list].sort((a, b) => (a.statement[sort.key] - b.statement[sort.key]) * sort.dir);
  }, [r, search, sort]);

  const reconciles = r ? Math.abs(r.rows.reduce((s, x) => s + x.statement.netProfit, 0) - r.total.netProfit) < 1 : false;
  const head = (key: SortKey, label: string) => (
    <th className="p-3 text-end font-medium">
      <button className="inline-flex items-center gap-1 hover:text-fg" onClick={() => setSort((s) => ({ key, dir: s.key === key ? (s.dir === 1 ? -1 : 1) : -1 }))}>
        {label}<ArrowUpDown className={`size-3 ${sort.key === key ? "text-primary" : "opacity-40"}`} />
      </button>
    </th>
  );

  return (
    <section className="space-y-4">
      <PageHeader title="تحليل الربحية" breadcrumb={["الربحية", "التحليل"]} icon={<ListTree className="size-5" />}
        subtitle={r ? `${periodText(r.from, r.to)} · حسب ${dimensionInfo[dimension].label}` : "…"} actions={<PeriodPicker period={period} />} />

      <Tabs active={dimension} onChange={(d) => { setDimension(d); setSelected(null); }} tabs={dimensions.map((d) => ({ key: d, label: dimensionInfo[d].plural }))} />

      {r && (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
          <MiniStat label="صافي المبيعات" value={amount(r.total.netSales)} />
          <MiniStat label="مجمل الربح" value={amount(r.total.grossProfit)} sub={pct(r.total.grossMargin)} />
          <MiniStat label="التكاليف التشغيلية" value={amount(r.total.costToServe)} sub={pct(r.total.netSales ? (r.total.costToServe / r.total.netSales) * 100 : 0)} />
          <MiniStat label="صافي الربح" value={amount(r.total.netProfit)} sub={pct(r.total.netMargin)} tone={r.total.netProfit < 0 ? "danger" : "success"} />
          <div className={`flex items-center gap-2 rounded-xl p-3 text-xs ${reconciles ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
            <Scale className="size-5 shrink-0" />
            {reconciles ? `مجموع ${r.rows.length} ${dimensionInfo[dimension].plural} يطابق الإجمالي حتى آخر ريال` : "مجموع الصفوف لا يطابق الإجمالي"}
          </div>
        </div>
      )}

      <Card padded={false}>
        <div className="flex items-center justify-between gap-2 border-b border-line p-3">
          <div className="w-72"><SearchInput value={search} onChange={setSearch} placeholder={`ابحث في ${dimensionInfo[dimension].plural}…`} /></div>
          <span className="text-xs text-muted">{rows.length} صف · اضغط على صف لتفصيله</span>
        </div>
        {ranking.isPending ? <div className="space-y-2 p-4">{[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-10" />)}</div> : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="bg-surface-alt/60 text-xs text-muted">
                <tr>
                  <th className="p-3 text-start font-medium">{dimensionInfo[dimension].label}</th>
                  {head("netSales", "صافي المبيعات")}
                  {head("grossProfit", "مجمل الربح")}
                  {head("costToServe", "التكاليف التشغيلية")}
                  {head("netProfit", "صافي الربح")}
                  {head("netMargin", "الهامش")}
                  <th className="p-3 text-center font-medium">مبيعات ← ربح</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((x, i) => (
                  <tr key={(x.id ?? "") + x.name} onClick={() => setSelected(x)} className="stagger cursor-pointer border-t border-line hover:bg-surface-alt/50" style={stagger(Math.min(i, 12))}>
                    <td className="p-3">
                      <span className="flex items-center gap-2"><b>{x.name}</b>{x.kind && <Badge tone={channelInfo[x.kind].tone}>{channelInfo[x.kind].label}</Badge>}</span>
                      <span className="block text-[11px] text-muted">{x.operations ? `${x.operations} ${x.kind && x.kind !== "Direct" ? "طلبية" : "فاتورة"}` : "بلا فواتير"}{x.insight && <span className="ms-2 font-semibold text-warning">{x.insight}</span>}</span>
                    </td>
                    <td className="p-3 text-end tabular-nums">{amount(x.statement.netSales)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(x.statement.grossProfit)}<span className="block text-[11px] text-faint">{pct(x.statement.grossMargin)}</span></td>
                    <td className="p-3 text-end tabular-nums">{amount(x.statement.costToServe)}<span className="block text-[11px] text-faint">{pct(x.statement.netSales ? (x.statement.costToServe / x.statement.netSales) * 100 : 0)}</span></td>
                    <td className={`p-3 text-end font-bold tabular-nums ${x.statement.netProfit < 0 ? "text-danger" : ""}`}>{amount(x.statement.netProfit)}</td>
                    <td className="p-3 text-end"><MarginPill value={x.statement.netMargin} /></td>
                    <td className="p-3 text-center"><RankShift sales={x.salesRank} profit={x.profitRank} /></td>
                  </tr>
                ))}
              </tbody>
              {r && (
                <tfoot className="border-t-2 border-line bg-surface-alt/60 font-bold">
                  <tr>
                    <td className="p-3">الإجمالي</td>
                    <td className="p-3 text-end tabular-nums">{amount(r.total.netSales)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(r.total.grossProfit)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(r.total.costToServe)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(r.total.netProfit)}</td>
                    <td className="p-3 text-end"><MarginPill value={r.total.netMargin} /></td>
                    <td />
                  </tr>
                </tfoot>
              )}
            </table>
          </div>
        )}
      </Card>

      {selected && <SliceDrawer row={selected} dimension={dimension} filter={f} onClose={() => setSelected(null)} />}
    </section>
  );
}


function SliceDrawer({ row, dimension, filter, onClose }: { row: RankRow; dimension: Dimension; filter: Filter; onClose: () => void }) {
  const { open } = useWorkspace();
  const own = filterOf(dimension, row);
  const value = Object.values(own)[0] as string | undefined;
  const scoped: Filter = { ...filter, ...own };
  const drill = drillOf(dimension, row);
  const overview = useQuery({ queryKey: ["profit", "overview", scoped], queryFn: () => profitApi.overview(scoped), enabled: !!value });
  const sub = useQuery({ queryKey: ["profit", "ranking", drill, scoped], queryFn: () => profitApi.ranking(drill, scoped), enabled: !!value });
  const s = row.statement;

  return (
    <Drawer open onClose={onClose} title={row.name}
      subtitle={<span className="flex flex-wrap items-center gap-2">{dimensionInfo[dimension].label} · صافي الربح <b className={s.netProfit < 0 ? "text-danger" : ""}>{amount(s.netProfit)}</b><MarginPill value={s.netMargin} /><RankShift sales={row.salesRank} profit={row.profitRank} /></span>}
      footer={value && dimension !== "Branch" && (
        <Button icon={<ReceiptText className="size-4" />} onClick={() => open({ key: `profit.operations:${value}`, screen: "profit.operations", title: `عمليات ${row.name}`, params: own as Record<string, string> })}>عملياته</Button>
      )}>
      <div className="space-y-5">
        {!value && <p className="rounded-lg bg-info-soft p-3 text-sm text-info">قيود لا تُنسب لـ{dimensionInfo[dimension].label} بعينه (تكاليف ميدانية بلا عميل، أو عمليات قناة الشركاء في أبعاد المناديب): تظهر صفاً صريحاً كي لا تضيع من الإجمالي.</p>}
        <Card padded={false} className="p-3"><StatementTable s={s} /></Card>
        <div>
          <h4 className="mb-2 font-bold">التكاليف التشغيلية</h4>
          <OperatingCostBars s={s} />
        </div>
        {overview.data && (
          <div>
            <h4 className="mb-2 font-bold">صافي الربح اليومي</h4>
            <SignedBarChart height={160} format={amount} data={overview.data.trend.map((d) => ({ label: fmtDate(d.date, { day: "numeric", month: "short" }), value: d.netProfit, detail: `مبيعات ${amount(d.netSales)}` }))} />
          </div>
        )}
        {value && (
          <div>
            <h4 className="mb-2 font-bold">{dimensionInfo[drill].plural} ضمن {row.name}</h4>
            {sub.isPending ? <Skeleton className="h-24" /> : (
              <ul className="space-y-1.5">
                {(sub.data?.rows ?? []).slice(0, 12).map((x) => (
                  <li key={(x.id ?? "") + x.name} className="flex items-center justify-between gap-2 rounded-lg bg-surface-alt px-3 py-2 text-sm">
                    <span className="min-w-0 truncate">{x.name}</span>
                    <span className="flex shrink-0 items-center gap-2 tabular-nums">
                      <span className="text-xs text-muted">{compact(x.statement.netSales)}</span>
                      <b className={x.statement.netProfit < 0 ? "text-danger" : ""}>{compact(x.statement.netProfit)}</b>
                      <MarginPill value={x.statement.netMargin} />
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </div>
        )}
      </div>
    </Drawer>
  );
}

// ---------------------------------------------------------------------------

/** ربحية العمليات: كل فاتورة ومرتجع وزيارة بلا بيع ورحلة بصافي ربحها؛ والخاسرة أولاً عند التصفية. */
export function ProfitOperationsScreen({ params }: { params?: Record<string, string> }) {
  const { open } = useWorkspace();
  const period = usePeriod(30);
  const [lossOnly, setLossOnly] = useState(params?.lossOnly === "true");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const scope: Filter = {
    repId: params?.repId, customerId: params?.customerId, productId: params?.productId, teamId: params?.teamId, territoryId: params?.territoryId,
    category: params?.category, partnerId: params?.partnerId, channel: params?.channel as Filter["channel"],
  };
  const q = { ...scope, from: period.from, to: period.to, lossOnly, search, page, pageSize: 25 };
  const ops = useQuery({ queryKey: ["profit", "operations", q], queryFn: () => profitApi.operations(q), placeholderData: (p) => p });

  const columns: Column<OperationRow>[] = [
    {
      key: "number", header: "العملية", value: (o) => o.number,
      render: (o) => (
        <span className="space-y-0.5">
          <b dir="ltr" className="block whitespace-nowrap text-end font-mono text-xs">{o.number}</b>
          <StatusBadge map={sourceInfo} value={o.source} dot={false} />
        </span>
      ),
    },
    { key: "date", header: "التاريخ", value: (o) => o.date, render: (o) => <span className="whitespace-nowrap text-muted">{fmtDate(o.date)}</span> },
    {
      key: "party", header: "العميل / المركز", value: (o) => o.customerName ?? o.repName,
      render: (o) => (
        <span>
          <span className="block">{o.customerName ?? "—"}</span>
          <span className="flex items-center gap-1.5 text-xs text-muted">{o.repName}{o.channel !== "Direct" && <Badge tone={channelInfo[o.channel].tone}>{channelInfo[o.channel].label}</Badge>}</span>
        </span>
      ),
    },
    { key: "sales", header: "صافي المبيعات", value: (o) => o.netSales, render: (o) => <span className="tabular-nums">{amount(o.netSales)}</span> },
    { key: "gp", header: "مجمل الربح", value: (o) => o.grossProfit, hidden: true, render: (o) => <span className="tabular-nums">{amount(o.grossProfit)}</span> },
    { key: "cost", header: "تكاليف تشغيلية", value: (o) => o.costToServe, hidden: true, render: (o) => <span className="tabular-nums">{amount(o.costToServe)}</span> },
    {
      key: "net", header: "صافي الربح", value: (o) => o.netProfit,
      render: (o) => (
        <span className="tabular-nums">
          <b className={o.netProfit < 0 ? "text-danger" : ""}>{amount(o.netProfit)}</b>
          {o.estimated && <span className="block text-[10px] text-warning" title="الحصة الميدانية تقديرية حتى إقفال الرحلة">فيه تقدير</span>}
        </span>
      ),
    },
    { key: "margin", header: "الهامش", value: (o) => o.margin, render: (o) => (o.netSales ? <MarginPill value={o.margin} /> : <span className="text-faint">—</span>) },
    { key: "state", header: "الحالة", value: (o) => (o.estimated ? "تقديري" : "فعلي"), hidden: true, render: (o) => (o.estimated ? <Badge tone="amber">فيه تقدير</Badge> : <Badge tone="green">فعلي</Badge>) },
  ];

  return (
    <section className="space-y-4">
      <PageHeader title="ربحية العمليات" breadcrumb={["الربحية", "العمليات"]} icon={<ReceiptText className="size-5" />}
        subtitle="كل عملية بقيودها: الإيراد، والبضاعة، والتكاليف التشغيلية المحمّلة عليها، وصافي ربحها — فواتير المناديب وطلبيات الموزعين والوكلاء" actions={<PeriodPicker period={period} />} />
      <DataTable columns={columns} rows={ops.data?.items} rowKey={(o) => o.sourceId} total={ops.data?.totalCount} page={page} pageSize={25} onPageChange={setPage}
        isLoading={ops.isPending} error={ops.error ? errorMessage(ops.error) : null} exportName="profit-operations" emptyText="لا عمليات في الفترة." quickSearch={false}
        filters={<>
          <Segmented aria-label="العمليات" value={lossOnly ? "loss" : "all"} onChange={(v) => { setLossOnly(v === "loss"); setPage(1); }}
            options={[{ value: "all", label: "كل العمليات" }, { value: "loss", label: "الخاسرة (الأكثر خسارة أولاً)" }]} />
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="رقم العملية أو العميل أو المندوب…" /></div>
          {Object.values(scope).some(Boolean) && <Badge tone="blue">مصفّاة على {Object.values(scope).filter(Boolean).length} بُعد</Badge>}
        </>}
        onRowOpen={(o) => open({ key: `profit.operation:${o.sourceId}`, screen: "profit.operation", title: `ربحية ${o.number}`, params: { id: o.sourceId } })} />
    </section>
  );
}

// ---------------------------------------------------------------------------

/**
 * تفصيل ربحية عملية (UC-14): كل قيد بأساس احتسابه ونسخة المعامل التي احتُسب بها (BR-16)، وربح كل صنف،
 * وهل حصتها الميدانية تقديرية أم فعلية بعد إقفال الرحلة، وإنذار الخسارة بأسبابه إن وُجد.
 */
export function ProfitOperationScreen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const { user } = useAuth();
  const { open } = useWorkspace();
  const queryClient = useQueryClient();
  const detail = useQuery({ queryKey: ["profit", "operation", id], queryFn: () => profitApi.operation(id), enabled: !!id });
  const ack = useMutation({
    mutationFn: (alertId: string) => profitApi.acknowledge(alertId),
    onSuccess: () => { toast.success("سُجل الاطلاع على الإنذار"); void queryClient.invalidateQueries({ queryKey: ["profit"] }); },
  });
  const d = detail.data;

  if (detail.isPending) return <Skeleton className="h-96 !rounded-2xl" />;
  if (detail.error || !d) return <EmptyState icon={<FileSearch className="size-6" />} title="لا قيود ربحية لهذه العملية" description={detail.error ? errorMessage(detail.error) : undefined} />;
  const s = d.statement;

  return (
    <section className="space-y-5">
      <PageHeader title={`ربحية ${d.number}`} breadcrumb={["الربحية", "العمليات", d.number]} icon={<Calculator className="size-5" />}
        subtitle={<span className="flex flex-wrap items-center gap-2"><Badge tone={sourceInfo[d.source].tone}>{sourceInfo[d.source].label}</Badge>{fmtDate(d.date)} · {d.repName}{d.customerName && ` ← ${d.customerName}`}{d.territoryName && ` · ${d.territoryName}`}
          {d.estimated ? <Badge tone="amber">فيها تقدير ميداني</Badge> : <Badge tone="green">تكاليف فعلية</Badge>}</span>}
        actions={<>
          {d.source === "Invoice" && can(user, Permissions.sales.read) && (
            <Button icon={<ExternalLink className="size-4" />} onClick={() => open({ key: `sales.invoice:${d.sourceId}`, screen: "sales.invoice", title: d.number, params: { id: d.sourceId } })}>الفاتورة</Button>
          )}
          {d.source === "PartnerOrder" && can(user, Permissions.distribution.read) && (
            <Button icon={<ExternalLink className="size-4" />} onClick={() => open({ key: `dist.order:${d.sourceId}`, screen: "dist.order", title: d.number, params: { id: d.sourceId } })}>الطلبية</Button>
          )}
        </>} />

      {d.alert && (
        <div className={`flex flex-wrap items-start gap-3 rounded-xl p-4 ${d.alert.acknowledgedAtUtc ? "bg-surface-alt" : "bg-danger-soft"}`}>
          <AlertOctagon className={`mt-0.5 size-5 ${d.alert.acknowledgedAtUtc ? "text-muted" : "text-danger"}`} />
          <div className="min-w-0 flex-1">
            <p className="font-bold">إنذار خسارة لحظة الترحيل: صافي {amount(d.alert.netProfit)} من مبيعات {amount(d.alert.netSales)}</p>
            <p className="text-sm">{d.alert.reasons}</p>
            {d.alert.acknowledgedAtUtc && <p className="mt-1 text-xs text-muted">اطّلع عليه {d.alert.acknowledgedByName} · {fmtDateTime(d.alert.acknowledgedAtUtc)}</p>}
          </div>
          {!d.alert.acknowledgedAtUtc && can(user, Permissions.profitability.alertsReceive) && (
            <Button size="sm" icon={<CheckCheck className="size-3.5" />} loading={ack.isPending} onClick={() => ack.mutate(d.alert!.id)}>تم الاطلاع</Button>
          )}
        </div>
      )}

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-[1.3fr_1fr]">
        <Card>
          <h3 className="font-bold">سلسلة صافي الربح</h3>
          <p className="mb-2 text-xs text-muted">من مجمل الربح {compact(s.grossProfit)} إلى الصافي عبر مجموعات التكاليف؛ كل بند بأرقامه في الجدول المجاور</p>
          <WaterfallChart steps={profitChain(s)} format={compact} base={s.netSales} height={250} totalColor="var(--sr-section-profit)" />
        </Card>
        <Card padded={false} className="p-3"><StatementTable s={s} /></Card>
      </div>

      {d.lines.length > 0 && (
        <Card padded={false}>
          <h3 className="border-b border-line p-4 font-bold">ربحية كل صنف</h3>
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="bg-surface-alt/60 text-xs text-muted"><tr>
                <th className="p-3 text-start font-medium">الصنف</th><th className="p-3 text-end font-medium">الكمية</th><th className="p-3 text-end font-medium">صافي المبيعات</th>
                <th className="p-3 text-end font-medium">تكلفة البضاعة</th><th className="p-3 text-end font-medium">مجمل الربح</th><th className="p-3 text-end font-medium">تكاليف تشغيلية</th>
                <th className="p-3 text-end font-medium">صافي الربح</th><th className="p-3 text-end font-medium">الهامش</th>
              </tr></thead>
              <tbody>
                {d.lines.map((l) => (
                  <tr key={l.productId ?? l.productName} className="border-t border-line">
                    <td className="p-3"><b>{l.productName}</b><span className="block text-[11px] text-muted">{l.category}</span></td>
                    <td className="p-3 text-end tabular-nums">{fmtNumber(l.quantity, 2)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(l.statement.netSales)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(-l.statement.cogs)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(l.statement.grossProfit)}</td>
                    <td className="p-3 text-end tabular-nums">{amount(l.statement.costToServe)}</td>
                    <td className={`p-3 text-end font-bold tabular-nums ${l.statement.netProfit < 0 ? "text-danger" : ""}`}>{amount(l.statement.netProfit)}</td>
                    <td className="p-3 text-end"><MarginPill value={l.statement.netMargin} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1.6fr_1fr]">
        <Card padded={false}>
          <h3 className="flex items-center gap-2 border-b border-line p-4 font-bold"><ListTree className="size-4" />القيود وأساس احتسابها</h3>
          <ul className="divide-y divide-line">
            {d.entries.map((e) => (
              <li key={e.id} className="flex items-start gap-3 px-4 py-2.5 text-sm">
                <span className={`mt-1 size-2 shrink-0 rounded-full ${e.amount >= 0 ? "bg-success" : "bg-danger"}`} />
                <span className="min-w-0 flex-1">
                  <span className="flex flex-wrap items-center gap-2"><b>{e.componentName}</b>{e.productName && <span className="text-xs text-muted">{e.productName}</span>}{e.isEstimate && <Badge tone="amber">تقديري</Badge>}</span>
                  {e.basis && <span className="block text-xs text-muted">{e.basis}</span>}
                  {e.parameters.length > 0 && <span className="mt-0.5 flex flex-wrap gap-1">{e.parameters.map((p) => <span key={p} className="rounded bg-surface-alt px-1.5 py-0.5 text-[10px] text-faint">{p}</span>)}</span>}
                </span>
                <b className={`shrink-0 tabular-nums ${e.amount < 0 ? "text-danger/90" : "text-success"}`}>{fmtNumber(e.amount, 2)}</b>
              </li>
            ))}
          </ul>
        </Card>
        <Card>
          <h3 className="mb-1 flex items-center gap-2 font-bold"><History className="size-4" />نسخ المعاملات المستخدمة</h3>
          <p className="mb-3 text-xs text-muted">BR-16: كل قيد يحفظ نسخة المعامل الذي احتُسب به؛ تغيير المعامل لاحقاً لا يغيّر هذه الأرقام (BR-14).</p>
          <ul className="space-y-2">
            {d.parameters.map((p) => (
              <li key={p.token} className="rounded-lg bg-surface-alt p-2.5 text-sm">
                <span className="flex justify-between gap-2"><b>{p.name}</b><b className="tabular-nums">{fmtNumber(p.value, 2)}</b></span>
                <span className="text-xs text-muted">{p.unit} · سارية من {fmtDate(p.effectiveFrom)}{p.effectiveTo && ` حتى ${fmtDate(p.effectiveTo)}`}</span>
              </li>
            ))}
            {d.parameters.length === 0 && <li className="text-sm text-faint">احتُسبت بالقيم الافتراضية.</li>}
          </ul>
        </Card>
      </div>
    </section>
  );
}

// ---------------------------------------------------------------------------

/** أسباب الخسارة كما يكتبها الخادم (ProfitComponents.LossReasons) مفصولة بـ « · »، تُصنَّف ببداياتها الثابتة. */
const lossCauses = [
  { key: "below-cost", label: "بيع دون التكلفة", prefix: "البيع دون التكلفة" },
  { key: "low-margin", label: "هامش مجمل منخفض", prefix: "هامش مجمل" },
  { key: "trade-discount", label: "خصم تجاري للشريك", prefix: "خصم تجاري" },
  { key: "discount", label: "خصم مرتفع", prefix: "خصم " },
  { key: "credit", label: "تكلفة ائتمان", prefix: "بيع آجل" },
  { key: "cost-to-serve", label: "تكلفة الخدمة تتجاوز المجمل", prefix: "تكلفة الخدمة" },
] as const;
type CauseKey = (typeof lossCauses)[number]["key"] | "other";
const causeLabel = (k: CauseKey) => lossCauses.find((c) => c.key === k)?.label ?? "أخرى";
const causesOf = (reasons: string): CauseKey[] =>
  reasons.split(" · ").map((r) => lossCauses.find((c) => r.startsWith(c.prefix))?.key ?? "other");
/** طلبية الشريك: المركز المسؤول هو الشريك نفسه (يأتي في خانة العميل)، لا القناة. */
const isPartnerOrder = (x: { invoiceNumber: string }) => x.invoiceNumber.startsWith("PO-");
const centerOf = (x: { invoiceNumber: string; repName: string; customerName: string }) => (isPartnerOrder(x) ? x.customerName : x.repName);

/**
 * إنذارات الخسارة (FR-30، BR-18): كل فاتورة أو طلبية رُحّلت خاسرة. أعلاها ملخص يجيب «لماذا نخسر ومن يسبب الخسارة»،
 * ثم جدول بسطر لكل إنذار؛ التفصيل الكامل (القيود والأسباب بالأرقام) في شاشة ربحية العملية عند النقر.
 */
export function ProfitAlertsScreen() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const [tab, setTab] = useState<"open" | "all">("open");
  const [cause, setCause] = useState<CauseKey | "">("");
  const [center, setCenter] = useState("");
  const [page, setPage] = useState(1);
  const alerts = useQuery({ queryKey: ["profit", "alerts", tab], queryFn: () => profitApi.alerts(tab === "open") });
  const ack = useAction({
    run: (id: string) => profitApi.acknowledge(id),
    failure: "تعذر التسجيل",
    invalidate: [["profit"]],
  });
  const ackAll = useAction({
    run: (ids: string[]) => forEachLimit(ids, 6, (id) => profitApi.acknowledge(id)),
    success: (n) => `سُجل الاطلاع على ${n} إنذاراً`,
    failure: "تعذر تسجيل الاطلاع",
    invalidate: [["profit"]],
  });
  const canAck = can(user, Permissions.profitability.alertsReceive);
  const a = alerts.data;
  const items = useMemo(() => (a?.items ?? []).map((x) => ({ ...x, causes: causesOf(x.reasons) })), [a]);

  // الملخص: الخسارة حسب السبب (للإنذار الواحد أكثر من سبب، فالمبالغ حسب السبب الرئيسي الأول) وحسب المركز
  const byCause = useMemo(() => {
    const m = new Map<CauseKey, { count: number; loss: number }>();
    for (const x of items) {
      const k = x.causes[0] ?? "other";
      const v = m.get(k) ?? { count: 0, loss: 0 };
      m.set(k, { count: v.count + 1, loss: v.loss + x.netProfit });
    }
    return [...m.entries()].map(([key, v]) => ({ key, ...v })).sort((x, y) => x.loss - y.loss);
  }, [items]);
  const byCenter = useMemo(() => {
    const m = new Map<string, { count: number; loss: number }>();
    for (const x of items) {
      const name = centerOf(x);
      const v = m.get(name) ?? { count: 0, loss: 0 };
      m.set(name, { count: v.count + 1, loss: v.loss + x.netProfit });
    }
    return [...m.entries()].map(([name, v]) => ({ name, ...v })).sort((x, y) => x.loss - y.loss).slice(0, 5);
  }, [items]);

  const shown = items.filter((x) => (!cause || x.causes.includes(cause)) && (!center || centerOf(x) === center));
  const openShown = shown.filter((x) => !x.acknowledgedAtUtc);
  const totalLoss = items.reduce((sum, x) => sum + x.netProfit, 0);
  const maxCause = Math.min(...byCause.map((c) => c.loss), -1);
  const maxCenter = Math.min(...byCenter.map((c) => c.loss), -1);

  const columns: Column<(typeof items)[number]>[] = [
    {
      key: "doc", header: "المستند", value: (x) => x.invoiceNumber,
      render: (x) => (
        <span className="space-y-0.5">
          <b dir="ltr" className="block whitespace-nowrap text-end font-mono text-xs">{x.invoiceNumber}</b>
          <Badge tone={isPartnerOrder(x) ? "violet" : "blue"}>{isPartnerOrder(x) ? "طلبية شريك" : "فاتورة"}</Badge>
        </span>
      ),
    },
    { key: "date", header: "التاريخ", value: (x) => x.date, render: (x) => <span className="whitespace-nowrap text-muted">{fmtDate(x.date)}</span> },
    {
      key: "party", header: "المركز", value: (x) => centerOf(x),
      render: (x) => <span><b className="block">{centerOf(x)}</b><span className="text-xs text-muted">{isPartnerOrder(x) ? "قناة الموزعين والوكلاء" : `← ${x.customerName}`}</span></span>,
    },
    {
      key: "causes", header: "السبب", value: (x) => x.causes.map(causeLabel).join("، "), mobile: false,
      render: (x) => (
        <span className="flex max-w-xs flex-wrap gap-1" title={x.reasons}>
          {x.causes.slice(0, 2).map((k) => <Badge key={k} tone="red">{causeLabel(k)}</Badge>)}
          {x.causes.length > 2 && <Badge>+{x.causes.length - 2}</Badge>}
        </span>
      ),
    },
    {
      key: "loss", header: "الخسارة", value: (x) => x.netProfit,
      render: (x) => <span className="tabular-nums"><b className="text-danger">{amount(x.netProfit)}</b><span className="block text-[11px] text-muted">من مبيعات {compact(x.netSales)}</span></span>,
    },
    {
      key: "state", header: "الحالة", value: (x) => (x.acknowledgedAtUtc ? 1 : 0),
      render: (x) => x.acknowledgedAtUtc
        ? <span className="text-xs text-muted">اطّلع {x.acknowledgedByName}</span>
        : <Badge tone="amber" dot>مفتوح · {fmtRelative(x.createdAtUtc)}</Badge>,
    },
    {
      key: "act", header: "", isAction: true,
      render: (x) => !x.acknowledgedAtUtc && canAck && (
        <Button size="sm" icon={<CheckCheck className="size-3.5" />} loading={ack.isPending && ack.variables === x.id} onClick={() => ack.mutate(x.id)}>تم الاطلاع</Button>
      ),
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="إنذارات الخسارة" breadcrumb={["الربحية", "الإنذارات"]} icon={<AlertOctagon className="size-5" />}
        subtitle="تصل لحظة ترحيل أي فاتورة أو طلبية صافي ربحها سالب، لكل من يغطي نطاقه المستند"
        actions={canAck && openShown.length > 1 && (
          <Button icon={<CheckCheck className="size-4" />} loading={ackAll.isPending}
            onClick={async () => {
              if (await confirmAction({ title: `تسجيل الاطلاع على ${openShown.length} إنذاراً`, message: "يُسجَّل اسمك ووقت الاطلاع على كل إنذار معروض حالياً.", confirmLabel: "تسجيل الاطلاع" }))
                ackAll.mutate(openShown.map((x) => x.id));
            }}>تم الاطلاع على المعروض</Button>
        )} />

      {alerts.isPending ? <Skeleton className="h-64 !rounded-xl" /> : items.length === 0 ? (
        <Card><EmptyState icon={<CheckCheck className="size-6" />} title="لا إنذارات" description={tab === "open" ? "لا مستندات خاسرة تنتظر الاطلاع." : "لم يُرحَّل أي مستند خاسر."} /></Card>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-[1fr_1fr_0.8fr]">
            <Card>
              <h3 className="font-bold">لماذا نخسر</h3>
              <p className="mb-3 text-xs text-muted">حسب السبب الرئيسي · انقر للتصفية</p>
              <ul className="space-y-2.5">
                {byCause.map((c) => (
                  <li key={c.key}>
                    <button type="button" onClick={() => { setCause(cause === c.key ? "" : c.key); setPage(1); }}
                      className={`w-full rounded-md px-1.5 py-1 text-start transition hover:bg-surface-alt ${cause === c.key ? "bg-danger-soft/60" : ""}`}>
                      <span className="mb-1 flex items-baseline justify-between gap-2 text-sm">
                        <span>{causeLabel(c.key)} <span className="text-xs text-faint">({c.count})</span></span>
                        <b className="tabular-nums text-danger">{compact(c.loss)}</b>
                      </span>
                      <span className="block h-1.5 overflow-hidden rounded-full bg-surface-alt"><span className="block h-full rounded-full bg-danger" style={{ width: `${(c.loss / maxCause) * 100}%` }} /></span>
                    </button>
                  </li>
                ))}
              </ul>
            </Card>
            <Card>
              <h3 className="font-bold">من يسبب الخسارة</h3>
              <p className="mb-3 text-xs text-muted">أكثر خمسة مراكز خسارة · انقر للتصفية</p>
              <ul className="space-y-2.5">
                {byCenter.map((c) => (
                  <li key={c.name}>
                    <button type="button" onClick={() => { setCenter(center === c.name ? "" : c.name); setPage(1); }}
                      className={`w-full rounded-md px-1.5 py-1 text-start transition hover:bg-surface-alt ${center === c.name ? "bg-danger-soft/60" : ""}`}>
                      <span className="mb-1 flex items-baseline justify-between gap-2 text-sm">
                        <span className="truncate">{c.name} <span className="text-xs text-faint">({c.count})</span></span>
                        <b className="tabular-nums text-danger">{compact(c.loss)}</b>
                      </span>
                      <span className="block h-1.5 overflow-hidden rounded-full bg-surface-alt"><span className="block h-full rounded-full bg-danger/70" style={{ width: `${(c.loss / maxCenter) * 100}%` }} /></span>
                    </button>
                  </li>
                ))}
              </ul>
            </Card>
            <div className="grid grid-cols-2 gap-3 lg:grid-cols-1">
              <StatCard label={tab === "open" ? "إنذارات مفتوحة" : "كل الإنذارات"} value={items.length} tone="danger" icon={<AlertOctagon className="size-5" />}
                hint={tab === "open" ? `من ${a?.total ?? 0} منذ البداية` : `${a?.open ?? 0} مفتوحة`} />
              <StatCard label="مجموع خسارتها" value={amount(totalLoss)} tone="warning" icon={<CircleDollarSign className="size-5" />}
                hint={`متوسط ${compact(totalLoss / Math.max(1, items.length))} للمستند`} />
            </div>
          </div>

          <DataTable columns={columns} rows={shown.slice((page - 1) * 20, page * 20)} rowKey={(x) => x.id} total={shown.length} page={page} pageSize={20} onPageChange={setPage}
            exportName="loss-alerts" emptyText="لا إنذارات بهذه التصفية."
            onRowOpen={(x) => open({ key: `profit.operation:${x.invoiceId}`, screen: "profit.operation", title: `ربحية ${x.invoiceNumber}`, params: { id: x.invoiceId } })}
            filters={<>
              <Segmented aria-label="الإنذارات" value={tab} onChange={(v) => { setTab(v); setPage(1); }}
                options={[{ value: "open", label: "المفتوحة", count: a?.open }, { value: "all", label: "الكل", count: a?.total }]} />
              {(cause || center) && (
                <button type="button" onClick={() => { setCause(""); setCenter(""); setPage(1); }}
                  className="inline-flex items-center gap-1.5 rounded-full bg-danger-soft px-3 py-1 text-xs font-semibold text-danger">
                  {[cause && causeLabel(cause), center].filter(Boolean).join(" · ")} ✕
                </button>
              )}
            </>} />
        </>
      )}
    </section>
  );
}

// ---------------------------------------------------------------------------

/**
 * معاملات التكلفة (FR-23): يضبطها المدير المالي وحده (BR-13) بنسخ مؤرخة؛ النسخة الجديدة تسري من اليوم أو بعده
 * ولا تعيد احتساب الماضي (BR-14)، وكل قيد يحفظ نسخته (BR-16). يُعرض لكل معامل أثره: عدد القيود المحتسبة بنسخته.
 */
export function CostParametersScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.profitability.costParametersManage);
  const params = useQuery({ queryKey: ["profit", "parameters"], queryFn: profitApi.parameters });
  const [editing, setEditing] = useState<CostParameter | null>(null);
  const [history, setHistory] = useState<CostParameter | null>(null);
  const grouped = Object.entries(Object.groupBy(params.data ?? [], (p) => p.nature)) as [CostParameter["nature"], CostParameter[]][];

  return (
    <section className="space-y-5">
      <PageHeader title="معاملات التكلفة" breadcrumb={["الربحية", "معاملات التكلفة"]} icon={<SlidersHorizontal className="size-5" />}
        subtitle="أساس احتساب التكاليف التشغيلية. التعديل نسخة جديدة تسري من تاريخ لاحق؛ العمليات السابقة تبقى بأرقامها (BR-14)." />
      {!canManage && <p className="rounded-lg bg-info-soft p-3 text-sm text-info">عرض فقط: ضبط المعاملات للمدير المالي (BR-13).</p>}
      {params.isPending ? <Skeleton className="h-60" /> : grouped.map(([nature, list]) => (
        <Card key={nature} padded={false}>
          <div className="flex flex-wrap items-center gap-2 border-b border-line px-5 py-3">
            <Badge tone={natureInfo[nature].tone}>{natureInfo[nature].label}</Badge>
            <span className="text-xs text-muted">{natureInfo[nature].hint}</span>
          </div>
          <ul className="divide-y divide-line">
            {list.map((p) => (
              <li key={p.key} className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 px-5 py-3 sm:grid-cols-[minmax(0,1.5fr)_minmax(0,1fr)_auto]">
                <div className="min-w-0" title={p.key}>
                  <p className="font-semibold">{p.name}</p>
                  <p className="truncate text-xs text-muted">{p.basis}</p>
                </div>
                <div className="text-end sm:text-start">
                  <p className="tabular-nums"><b className="text-lg">{fmtNumber(p.current?.value ?? p.default, 2)}</b> <span className="text-xs text-muted">{p.unit}</span></p>
                  <p className="text-[11px] text-faint">
                    {p.current ? `من ${fmtDate(p.current.effectiveFrom)} · ${p.current.setByName}` : "القيمة الافتراضية"} · {fmtNumber(p.entriesUsingCurrent, 0)} قيد
                  </p>
                  {p.upcoming && <Badge tone="violet"><Sparkles className="size-3" />{fmtNumber(p.upcoming.value, 2)} من {fmtDate(p.upcoming.effectiveFrom)}</Badge>}
                </div>
                <div className="col-span-2 flex justify-end gap-1.5 sm:col-span-1">
                  <Button size="sm" variant="ghost" icon={<History className="size-3.5" />} onClick={() => setHistory(p)}>السجل ({p.history.length})</Button>
                  {canManage && <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => setEditing(p)}>نسخة جديدة</Button>}
                </div>
              </li>
            ))}
          </ul>
        </Card>
      ))}
      <ParameterModal param={editing} onClose={() => setEditing(null)} />
      <Drawer open={!!history} onClose={() => setHistory(null)} title={history?.name ?? ""} subtitle="نسخ المعامل عبر الزمن: لا تُحذف ولا تتداخل">
        <ol className="relative space-y-4 border-s-2 border-line ps-5">
          {history?.history.map((v) => (
            <li key={v.id} className="relative">
              <span className="absolute -start-[1.6rem] top-1 size-3 rounded-full bg-[var(--sr-section-profit)]" />
              <p className="text-lg font-bold tabular-nums">{fmtNumber(v.value, 2)} <span className="text-xs font-normal text-muted">{history.unit}</span></p>
              <p className="text-xs text-muted">من {fmtDate(v.effectiveFrom)} {v.effectiveTo ? `حتى ${fmtDate(v.effectiveTo)}` : "(سارية)"} · {v.setByName}</p>
              {v.note && <p className="text-xs">«{v.note}»</p>}
            </li>
          ))}
        </ol>
      </Drawer>
    </section>
  );
}

function ParameterModal({ param, onClose }: { param: CostParameter | null; onClose: () => void }) {
  const tomorrow = toIso(new Date(Date.now() + 864e5));
  const [value, setValue] = useState("");
  const [from, setFrom] = useState(tomorrow);
  const [note, setNote] = useState("");
  const save = useAction({
    run: () => profitApi.setParameter(param!.key, Number(value), from, note || undefined),
    success: () => ["حُفظت النسخة الجديدة", `تسري من ${fmtDate(from)}؛ العمليات قبلها تبقى بأرقامها.`],
    failure: "تعذر الحفظ",
    invalidate: [["profit", "parameters"]],
    onSuccess: () => {
      setValue("");
      setNote("");
      onClose();
    },
  });
  return (
    <FormModal open={!!param} onClose={onClose} title={`نسخة جديدة: ${param?.name ?? ""}`} submitLabel="حفظ"
      submitting={save.isPending} canSubmit={!(value === "" || Number.isNaN(Number(value)))} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        <p className="rounded-lg bg-surface-alt p-3 text-sm">السارية الآن: <b className="tabular-nums">{fmtNumber(param?.current?.value ?? param?.default, 2)}</b> {param?.unit}. النسخة الجديدة تبدأ من اليوم أو بعده وتُغلق السارية في اليوم السابق لها.</p>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label={`القيمة (${param?.unit ?? ""})`} required><TextInput type="number" value={value} onChange={(e) => setValue(e.target.value)} autoFocus /></Field>
          <Field label="تسري من" required><DateInput value={from} min={toIso(new Date())} onChange={(e) => setFrom(e.target.value)} /></Field>
        </div>
        <Field label="ملاحظة (سبب التغيير)"><TextInput value={note} onChange={(e) => setNote(e.target.value)} placeholder="مثل: الزيادة الرسمية لسعر الوقود" /></Field>
      </div>
    </FormModal>
  );
}
