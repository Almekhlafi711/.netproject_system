import { useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Activity, AlertOctagon, ArrowLeftRight, Check, Eye, Hourglass, Lightbulb, Play, Scale, ShieldCheck, TrendingDown, TrendingUp, Trophy, Users, X,
} from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, fmtNumber } from "../../lib/format";
import { useWorkspace } from "../../workspace/workspace";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { SignedBarChart, Sparkline } from "../../components/ui/charts";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, StatusBadge, TextArea } from "../../components/ui/fields";
import { Drawer, Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import {
  actionInfo, amount, causeLabel, channelInfo, compact, forecastApi, forecastStatusInfo, recommendationStatusInfo,
  type ChannelCostRow, type ForecastView, type OptionLine, type RecommendationStatus, type RecommendationView,
} from "./profit-api";
import { PeriodPicker, periodText, usePeriod } from "./profit-common";

// ============================================================================
// التنبؤ والإنذار المبكر والتوصيات ومفاضلة القنوات (FR-29..32، UC-34/35): لكل مركز ربحية تقدير صافي ربحه في فترة
// التنبؤ مع المؤشرات المسببة، والتوصيات الوقائية بدورتها (قبول ← اعتماد المدير العام ← تطبيق)، ومقارنة تكلفة كل
// شريك بتكلفة تغطية منطقته بمناديب الشركة.
// ============================================================================

type Tab = "forecast" | "recommendations" | "channels";

export function ForecastScreen({ params }: { params?: Record<string, string> }) {
  const [tab, setTab] = useState<Tab>((params?.tab as Tab) ?? "forecast");
  const board = useQuery({ queryKey: ["profit", "forecast"], queryFn: forecastApi.board });
  const recs = useQuery({ queryKey: ["profit", "recommendations"], queryFn: () => forecastApi.recommendations() });
  const proposed = (recs.data ?? []).filter((r) => r.status === "Proposed").length;

  return (
    <section className="space-y-4">
      <PageHeader title="التنبؤ والتوصيات" breadcrumb={["الربحية", "التنبؤ والتوصيات"]} icon={<Activity className="size-5" />}
        subtitle={board.data?.runAtUtc
          ? `آخر تحليل ${fmtDateTime(board.data.runAtUtc)} · فترة التحليل ${board.data.analysisDays} يوماً · التنبؤ ${board.data.horizonDays} يوماً`
          : "لم يُشغَّل التحليل بعد — يعمل تلقائياً كل ليلة"} />
      <Tabs active={tab} onChange={setTab} tabs={[
        { key: "forecast", label: "التنبؤ والإنذار المبكر", icon: <TrendingDown className="size-4" />, count: board.data ? board.data.atRisk + board.data.declining : undefined },
        { key: "recommendations", label: "التوصيات", icon: <Lightbulb className="size-4" />, count: proposed || undefined },
        { key: "channels", label: "مفاضلة القنوات", icon: <ArrowLeftRight className="size-4" /> },
      ]} />
      {tab === "forecast" && <ForecastTab />}
      {tab === "recommendations" && <RecommendationsTab />}
      {tab === "channels" && <ChannelsTab />}
    </section>
  );
}

// ---------------------------------------------------------------------------

function ForecastTab() {
  const { user } = useAuth();
  const board = useQuery({ queryKey: ["profit", "forecast"], queryFn: forecastApi.board });
  const run = useAction({
    run: forecastApi.run,
    success: (r) => ["اكتمل التحليل", `${r.centers} مركز · ${r.atRisk} يتجه للخسارة · ${r.newRecommendations} توصية جديدة · ${r.alerts} إنذار`],
    failure: "تعذر التشغيل",
    invalidate: [["profit"]],
  });
  const b = board.data;
  const [selected, setSelected] = useState<ForecastView | null>(null);
  const ranked = rankByRisk(b?.centers ?? []);
  const forecastColumns: Column<ForecastView>[] = [
    {
      key: "center", header: "المركز", value: (c) => c.centerName,
      render: (c) => <span className="flex flex-wrap items-center gap-1.5"><b>{c.centerName}</b><Badge tone={channelInfo[c.centerKind].tone}>{channelInfo[c.centerKind].label}</Badge></span>,
    },
    {
      key: "status", header: "الحالة", value: (c) => riskOrder[c.status],
      render: (c) => (
        <span className="space-y-0.5">
          <StatusBadge map={forecastStatusInfo} value={c.status} />
          {c.status === "AtRisk" && c.daysToLoss !== null && <span className="block text-[11px] font-semibold text-danger">{c.daysToLoss === 0 ? "خاسر الآن" : `خسارة خلال ${c.daysToLoss} يوماً`}</span>}
          {c.pattern && <span className="flex items-center gap-1 text-[11px] text-warning"><Eye className="size-3" />نمط خفي</span>}
        </span>
      ),
    },
    {
      key: "trend", header: "الاتجاه الأسبوعي", value: (c) => c.slopePerWeek, mobile: false,
      render: (c) => c.series.length < 2 ? <span className="text-faint">—</span> : (
        <span className="flex items-center gap-2">
          <span className="w-24"><Sparkline data={c.series.map((w) => w.netProfit)} color={c.slopePerWeek < 0 ? "var(--sr-danger)" : "var(--sr-success)"} height={28} /></span>
          <b className={`whitespace-nowrap text-xs tabular-nums ${c.slopePerWeek < 0 ? "text-danger" : "text-success"}`}>{c.slopePerWeek > 0 ? `\u200E+${compact(c.slopePerWeek)}` : compact(c.slopePerWeek)}</b>
        </span>
      ),
    },
    { key: "period", header: "صافي الفترة", value: (c) => c.periodNetProfit, render: (c) => <span className={`tabular-nums ${c.periodNetProfit < 0 ? "text-danger" : ""}`}>{compact(c.periodNetProfit)}</span> },
    {
      key: "forecast", header: `المتوقع (${b?.horizonDays ?? 30} يوماً)`, value: (c) => c.forecastNetProfit,
      render: (c) => <b className={`tabular-nums ${c.forecastNetProfit < 0 ? "text-danger" : "text-success"}`}>{compact(c.forecastNetProfit)}</b>,
    },
    { key: "cause", header: "السبب الرئيسي", value: (c) => causeLabel[c.primaryCause], mobile: false, render: (c) => <span className="text-xs text-muted">{causeLabel[c.primaryCause]}</span> },
  ];
  const turning = (b?.centers ?? []).filter((c) => c.daysToLoss !== null && c.daysToLoss > 0 && c.status === "AtRisk").sort((x, y) => x.daysToLoss! - y.daysToLoss!);
  const hidden = (b?.centers ?? []).filter((c) => c.pattern).length;

  return (
    <div className="space-y-4">
      {turning.length > 0 && (
        <div className="flex flex-wrap items-center gap-3 rounded-xl bg-danger-soft px-4 py-3 text-sm text-danger ring-1 ring-danger/20">
          <Hourglass className="size-5 shrink-0" />
          <p className="min-w-0 flex-1">
            <b>{turning[0]!.centerName}</b> رابح اليوم لكنه <b>يتحول إلى خسارة صافية خلال {turning[0]!.daysToLoss} يوماً</b> إن استمر على نمطه
            {turning.length > 1 && <> — ومعه {turning.length - 1} مركز آخر يتجه للتحول نفسه</>}.
          </p>
        </div>
      )}
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <StatCard label="يتجه للخسارة" value={b?.atRisk ?? 0} tone="danger" icon={<AlertOctagon className="size-5" />} hint={turning.length ? `${turning.length} رابح اليوم سيتحول خلال الفترة` : "صافي ربح متوقع سالب"} />
        <StatCard label="يتراجع" value={b?.declining ?? 0} tone="warning" icon={<TrendingDown className="size-5" />} />
        <StatCard label="أنماط خفية" value={hidden} tone={hidden ? "warning" : "success"} icon={<Eye className="size-5" />} hint={b?.insufficient ? `مبيعات تصعد والربحية تتآكل · ${b.insufficient} بلا بيانات كافية` : "مبيعات تصعد والربحية تتآكل"} />
        <StatCard label="صافي الربح المتوقع (المراكز)" value={compact(b?.forecastTotal ?? 0)} tone={(b?.forecastTotal ?? 0) < 0 ? "danger" : "success"} icon={<Activity className="size-5" />}
          hint={b ? `خلال ${b.horizonDays} يوماً` : undefined} />
        <div className="flex flex-col justify-between gap-2 rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
          <p className="text-xs text-muted">{b?.analysisFrom ? `يُحلَّل ${fmtDate(b.analysisFrom)} ← ${fmtDate(b.analysisTo!)} أسبوعاً بأسبوع` : "لا تحليل بعد"}</p>
          {can(user, Permissions.profitability.alertsReceive)
            ? <Button variant="primary" icon={<Play className="size-4" />} loading={run.isPending} onClick={() => run.mutate()}>حلّل الآن</Button>
            : <span className="text-xs text-faint">يعمل التحليل كل ليلة تلقائياً</span>}
        </div>
      </div>

      {board.isPending ? <Skeleton className="h-72 !rounded-xl" />
        : !b || b.centers.length === 0 ? <Card><EmptyState icon={<Activity className="size-6" />} title="لا نتائج تنبؤ بعد" description="شغّل التحليل أو انتظر التشغيل الليلي." /></Card>
        : <DataTable columns={forecastColumns} rows={ranked} rowKey={(c) => c.id} total={ranked.length} page={1} pageSize={Math.max(ranked.length, 1)} onPageChange={() => {}}
            onRowOpen={setSelected} exportName="profit-forecast" emptyText="لا مراكز." />}

      <Drawer open={!!selected} onClose={() => setSelected(null)} title={selected?.centerName ?? ""}
        subtitle={selected && <span className="flex flex-wrap items-center gap-2"><Badge tone={channelInfo[selected.centerKind].tone}>{channelInfo[selected.centerKind].label}</Badge><StatusBadge map={forecastStatusInfo} value={selected.status} /></span>}>
        {selected && b && <CenterDetail c={selected} horizon={b.horizonDays} />}
      </Drawer>
    </div>
  );
}

/** ترتيب الخطر: يتجه للخسارة (الأقرب تحولاً أولاً) ← يتراجع ← نمط خفي ← مستقر ← يتحسن ← بلا بيانات. */
const riskOrder: Record<ForecastView["status"], number> = { AtRisk: 0, Declining: 1, Stable: 2, Improving: 3, InsufficientData: 4 };
const rankByRisk = (centers: ForecastView[]) =>
  [...centers].sort((x, y) => riskOrder[x.status] - riskOrder[y.status] || Number(!!y.pattern) - Number(!!x.pattern) || (x.daysToLoss ?? 999) - (y.daysToLoss ?? 999));

/** تفصيل مركز (في اللوحة الجانبية): الإنذار، والنمط، والأرقام، والاتجاه الأسبوعي، والأسباب، والمؤشرات. */
function CenterDetail({ c, horizon }: { c: ForecastView; horizon: number }) {
  const { open } = useWorkspace();
  return (
    <div className="space-y-4">
      <p className="text-xs text-muted">السبب الرئيسي: {causeLabel[c.primaryCause]}{c.alerted && " · أُنذرت الإدارة"}</p>

      {c.daysToLoss !== null && c.status === "AtRisk" && (
        <p className="mt-3 flex items-start gap-2 rounded-lg bg-danger-soft px-3 py-2 text-sm text-danger">
          <Hourglass className="mt-0.5 size-4 shrink-0" />
          {c.daysToLoss === 0
            ? <span><b>خاسر الآن</b> على اتجاه فترة التحليل</span>
            : <span><b>يتحول إلى خسارة صافية خلال {c.daysToLoss} يوماً</b> إن استمر على النمط نفسه</span>}
        </p>
      )}
      {c.pattern && (
        <p className="mt-2 flex items-start gap-2 rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning">
          <Eye className="mt-0.5 size-3.5 shrink-0" /><span>{c.pattern}</span>
        </p>
      )}

      {c.status !== "InsufficientData" && (
        <>
          <div className="mt-3 grid grid-cols-3 gap-2 text-center">
            <span className="rounded-lg bg-surface-alt p-2 text-xs">صافي الفترة<b className={`block text-sm tabular-nums ${c.periodNetProfit < 0 ? "text-danger" : ""}`}>{compact(c.periodNetProfit)}</b></span>
            <span className="rounded-lg bg-surface-alt p-2 text-xs">الميل الأسبوعي<b className={`block text-sm tabular-nums ${c.slopePerWeek < 0 ? "text-danger" : "text-success"}`}>{c.slopePerWeek > 0 ? `\u200E+${compact(c.slopePerWeek)}` : compact(c.slopePerWeek)}</b></span>
            <span className={`rounded-lg p-2 text-xs ${c.forecastNetProfit < 0 ? "bg-danger-soft text-danger" : "bg-success-soft text-success"}`}>المتوقع ({horizon} يوماً)<b className="block text-sm tabular-nums">{compact(c.forecastNetProfit)}</b></span>
          </div>
          <div className="mt-3">
            <SignedBarChart height={110} format={amount} data={c.series.map((w) => ({ label: fmtDate(w.week, { day: "numeric", month: "short" }), value: w.netProfit, detail: `مبيعات ${amount(w.netSales)}` }))} />
          </div>
        </>
      )}

      {c.causes.length > 0 && (
        <ul className="mt-3 space-y-1 text-sm">{c.causes.map((x) => <li key={x} className="flex gap-2"><span className="mt-2 size-1.5 shrink-0 rounded-full bg-current opacity-50" />{x}</li>)}</ul>
      )}

      {c.indicators.length > 0 && (
        <details className="mt-3 rounded-lg bg-surface-alt/60 p-2 text-xs">
          <summary className="cursor-pointer font-semibold">المؤشرات واتجاهها</summary>
          <table className="mt-2 w-full">
            <tbody>
              {c.indicators.map((i) => (
                <tr key={i.key} className="border-t border-line">
                  <td className="py-1.5">{i.name}</td>
                  <td className="py-1.5 text-end tabular-nums">{i.unit === "%" ? `${fmtNumber(i.average, 1)}%` : amount(i.average)}</td>
                  <td className={`py-1.5 text-end tabular-nums ${i.worsening ? "font-bold text-danger" : "text-muted"}`}>{i.slopePerWeek > 0 ? `\u200E+${fmtNumber(i.slopePerWeek, 2)}` : fmtNumber(i.slopePerWeek, 2)}{i.unit === "%" ? " نقطة" : ""}/أسبوع</td>
                  <td className="py-1.5 text-end tabular-nums">{i.worsening ? `أثره ${amount(i.impactOverHorizon)}` : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      )}

      <div className="mt-3 flex flex-wrap gap-2">
        <Button size="sm" icon={<TrendingUp className="size-3.5" />} onClick={() => open({ key: `profit.operations:${c.centerId}`, screen: "profit.operations", title: `عمليات ${c.centerName}`, params: c.centerKind === "Direct" ? { repId: c.centerId } : { partnerId: c.centerId } })}>عملياته</Button>
        {c.centerKind === "Direct" && <Button size="sm" variant="ghost" onClick={() => open({ key: `team.rep:${c.centerId}`, screen: "team.rep", title: c.centerName, params: { repId: c.centerId, name: c.centerName } })}>ملف المندوب</Button>}
      </div>
    </div>
  );
}

// ---------------------------------------------------------------------------

function RecommendationsTab() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<RecommendationStatus | "">("Proposed");
  const [dismissing, setDismissing] = useState<RecommendationView | null>(null);
  const [reason, setReason] = useState("");
  const recs = useQuery({ queryKey: ["profit", "recommendations"], queryFn: () => forecastApi.recommendations() });
  const canDecide = can(user, Permissions.profitability.recommendationsDecide);
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["profit", "recommendations"] });
  const accept = useAction({
    run: (id: string) => forecastApi.accept(id),
    success: () => ["رُفعت التوصية للاعتماد", "تُطبَّق فور اعتماد المدير العام، ويصلك إشعار بالقرار."],
    failure: "تعذر الرفع",
    invalidate: [["gov"]],
    onSuccess: () => { refresh(); },
  });
  const dismiss = useAction({
    run: () => forecastApi.dismiss(dismissing!.id, reason),
    success: () => ["رُفضت التوصية", "سُجل سبب الرفض"],
    failure: "تعذر الرفض",
    onSuccess: () => {
      setDismissing(null);
      setReason("");
      refresh();
    },
  });
  const all = recs.data ?? [];
  const list = all.filter((r) => !status || r.status === status);
  const count = (s: RecommendationStatus) => all.filter((r) => r.status === s).length;

  return (
    <div className="space-y-4">
      <p className="rounded-xl bg-info-soft p-3 text-sm text-info">
        يقترح المحرك إجراءً وقائياً لكل طرف متراجع بحسب سببه: <b>تعديل المسار</b> لتكلفة الخدمة، و<b>حصص الأصناف الاستراتيجية</b> لهبوط الهامش، و<b>تجميد البيع الآجل</b> لبطء التحصيل، و<b>مراجعة شروط الشريك</b> لخصم يتجاوز هامشه.
        لا يُطبَّق أي إجراء إلا بعد قبول مدير المبيعات واعتماد المدير العام، ويُسجَّل أثره في سجل التدقيق.
      </p>
      <Tabs active={status} onChange={setStatus} tabs={[
        { key: "Proposed" as const, label: "بانتظار المراجعة", count: count("Proposed") || undefined },
        { key: "Submitted", label: "بانتظار الاعتماد", count: count("Submitted") || undefined },
        { key: "Applied", label: "المطبقة", count: count("Applied") || undefined },
        { key: "Dismissed", label: "المرفوضة" },
        { key: "Rejected", label: "رفضها المعتمِد" },
        { key: "", label: "الكل" },
      ]} />
      {recs.isPending ? <Skeleton className="h-48" /> : list.length === 0 ? (
        <EmptyState icon={<Lightbulb className="size-6" />} title="لا توصيات هنا" description={status === "Proposed" ? "تظهر التوصيات عند تحديد التنبؤ طرفاً متراجعاً بسبب يملك النظام رافعته." : undefined} />
      ) : (
        <div className="grid grid-cols-1 gap-3 xl:grid-cols-2">
          {list.map((r, i) => (
            <Card key={r.id} className="stagger" style={stagger(Math.min(i, 10))}>
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                  <p className="font-bold">{r.title}</p>
                  <p className="text-xs text-muted">{r.centerName} · السبب: {causeLabel[r.cause]} · {fmtDateTime(r.createdAtUtc)}</p>
                </div>
                <span className="flex gap-1.5"><Badge tone={actionInfo[r.action].tone}>{actionInfo[r.action].label}</Badge><Badge tone={recommendationStatusInfo[r.status].tone}>{recommendationStatusInfo[r.status].label}</Badge></span>
              </div>
              <div className="mt-3 flex items-center justify-between rounded-lg bg-success-soft px-3 py-2 text-sm text-success">
                <span>الأثر الشهري المتوقع على صافي الربح</span><b className="tabular-nums">+{amount(r.expectedMonthlyImpact)}</b>
              </div>
              <ul className="mt-3 space-y-1 text-sm">{r.rationale.split("\n").map((x) => <li key={x} className="flex gap-2"><span className="mt-2 size-1.5 shrink-0 rounded-full bg-current opacity-50" />{x}</li>)}</ul>
              <Parameters r={r} />
              {(r.reviewedByName || r.decidedByName) && (
                <ol className="mt-3 space-y-1 border-s-2 border-line ps-3 text-xs text-muted">
                  {r.reviewedByName && <li>{r.status === "Dismissed" ? "رفضها" : "قبلها"} {r.reviewedByName} · {r.reviewedAtUtc && fmtDateTime(r.reviewedAtUtc)}{r.dismissReason && ` — «${r.dismissReason}»`}</li>}
                  {r.decidedByName && <li>{r.status === "Applied" ? "اعتمدها" : r.status === "Rejected" ? "رفضها" : "أعادها"} {r.decidedByName} · {r.decidedAtUtc && fmtDateTime(r.decidedAtUtc)}{r.decisionNote && ` — «${r.decisionNote}»`}</li>}
                  {r.appliedResult && <li className="font-semibold text-success">{r.appliedResult}</li>}
                </ol>
              )}
              {r.status === "Proposed" && canDecide && (
                <div className="mt-3 flex gap-2">
                  <Button variant="primary" icon={<Check className="size-4" />} loading={accept.isPending && accept.variables === r.id} onClick={() => accept.mutate(r.id)}>قبول ورفع للاعتماد</Button>
                  <Button variant="danger" icon={<X className="size-4" />} onClick={() => setDismissing(r)}>رفض</Button>
                </div>
              )}
              {r.status === "Submitted" && <p className="mt-3 flex items-center gap-2 text-xs text-info"><ShieldCheck className="size-4" />في مركز الاعتمادات بانتظار المدير العام — لا تُطبَّق قبل قراره.</p>}
            </Card>
          ))}
        </div>
      )}
      <FormModal open={!!dismissing} onClose={() => setDismissing(null)} title="رفض التوصية" submitLabel="رفض"
        submitting={dismiss.isPending} canSubmit={!!reason.trim()} onSubmit={() => dismiss.mutate()} danger>
        <Field label="سبب الرفض" required hint="يُسجَّل مع التوصية (UC-35: تُغلق مع تسجيل السبب)"><TextArea value={reason} onChange={(e) => setReason(e.target.value)} /></Field>
      </FormModal>
    </div>
  );
}

/** معطيات الإجراء كما ستُطبَّق: العملاء أو المزيج أو الخصم المقترح. */
function Parameters({ r }: { r: RecommendationView }) {
  const p = r.parameters as {
    customers?: { id: string; name: string; overdue?: number; netProfit?: number }[];
    mix?: { category: string; amount: number; quantity: number }[]; month?: string;
    currentPercent?: number; proposedPercent?: number;
  };
  if (p.customers?.length) {
    return (
      <div className="mt-3 rounded-lg bg-surface-alt p-2.5 text-sm">
        <p className="mb-1 text-xs font-semibold text-muted">{r.action === "CreditFreeze" ? "العملاء المشمولون (البيع نقداً فقط)" : "العملاء المستبعدون من خطة الأسبوع القادم"}</p>
        <ul className="space-y-1">{p.customers.map((c) => <li key={c.id} className="flex justify-between gap-2"><span>{c.name}</span><b className="tabular-nums text-danger">{amount(c.overdue ?? c.netProfit ?? 0)}</b></li>)}</ul>
      </div>
    );
  }
  if (p.mix?.length) {
    return (
      <div className="mt-3 rounded-lg bg-surface-alt p-2.5 text-sm">
        <p className="mb-1 text-xs font-semibold text-muted">مزيج هدف {p.month?.slice(0, 7)} المقترح (مسودة تُعتمد في شاشة الأهداف)</p>
        <ul className="space-y-1">{p.mix.map((m) => <li key={m.category} className="flex justify-between gap-2"><span>{m.category}</span><b className="tabular-nums">{amount(m.amount)}</b></li>)}</ul>
      </div>
    );
  }
  if (p.proposedPercent !== undefined) {
    return (
      <div className="mt-3 flex items-center justify-center gap-3 rounded-lg bg-surface-alt p-3 text-sm">
        <span>الخصم الحالي <b className="tabular-nums">{fmtNumber(p.currentPercent, 1)}%</b></span><span className="text-muted">←</span><span>المقترح <b className="tabular-nums text-success">{fmtNumber(p.proposedPercent, 1)}%</b></span>
      </div>
    );
  }
  return null;
}

// ---------------------------------------------------------------------------

function ChannelsTab() {
  const period = usePeriod(90);
  const data = useQuery({ queryKey: ["profit", "channels", period.from, period.to], queryFn: () => forecastApi.channels(period.from, period.to), placeholderData: (p) => p });
  const d = data.data;
  const [selected, setSelected] = useState<ChannelCostRow | null>(null);
  const toDirect = (d?.rows ?? []).filter((r) => r.winner === "Direct");
  const channelColumns: Column<ChannelCostRow>[] = [
    {
      key: "partner", header: "الشريك", value: (r) => r.partnerName,
      render: (r) => <span><b className="flex items-center gap-1.5">{r.partnerName}<Badge tone={channelInfo[r.kind].tone}>{channelInfo[r.kind].label}</Badge></b><span className="text-xs text-muted">{r.territoryName ?? "بلا منطقة"}</span></span>,
    },
    { key: "partnerNet", header: "صافي ربح الشريك", value: (r) => r.netProfit, render: (r) => <b className={`tabular-nums ${r.netProfit < 0 ? "text-danger" : ""}`}>{compact(r.netProfit)}</b> },
    {
      key: "directNet", header: "لو غطاها مناديبنا", value: (r) => r.directNetProfit,
      render: (r) => <span className="tabular-nums"><b className={r.directNetProfit < 0 ? "text-danger" : ""}>{compact(r.directNetProfit)}</b><span className="block text-[11px] text-muted">{r.repsToHire} مندوب</span></span>,
    },
    {
      key: "gap", header: "الفرق", value: (r) => r.profitGap,
      render: (r) => <b className={`tabular-nums ${r.profitGap > 0 ? "text-warning" : "text-success"}`}>{r.profitGap > 0 ? `\u200E+${compact(r.profitGap)}` : compact(r.profitGap)}</b>,
    },
    {
      key: "decision", header: "القرار", value: (r) => r.verdict,
      render: (r) => <Badge tone={winnerInfo[r.winner].tone} dot>{r.winner === "Direct" ? "المناديب أربح" : r.winner === "Partner" ? "الإبقاء على الشريك" : r.verdict}</Badge>,
    },
  ];
  const keep = (d?.rows ?? []).filter((r) => r.winner === "Partner");
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="text-sm text-muted">{d ? `${periodText(d.from, d.to)} · متوسط مبيعات المندوب الشهرية ${compact(d.repMonthlySales)}` : "…"}</p>
        <PeriodPicker period={period} />
      </div>
      <p className="rounded-xl bg-surface-alt p-3 text-xs leading-relaxed text-muted">
        السؤال: <b className="text-fg">هل استمرار الموزع/الوكيل في منطقته أربح للشركة، أم استبداله بمناديب وأسطول تابع لها؟</b> البضاعة وتكلفتها
        ومرتجعاتها واحدة في الخيارين، فالفرق في صافي الربح أثر القناة وحدها. خيار الشريك فعلي من الدفتر، وخيار المناديب بتكاليف مناديب المنطقة نفسها الفعلية
        (أو متوسط الشركة إن لم يخدمها مناديب) وبعدد المناديب الذي يتطلبه الحجم.
      </p>
      {d && d.rows.length > 0 && (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
          <StatCard label="الشراكة فيها أربح" value={keep.length} tone="success" icon={<ShieldCheck className="size-5" />} hint={`مكسب الإبقاء ${compact(-keep.reduce((s, r) => s + r.profitGap, 0))}`} />
          <StatCard label="المناديب فيها أربح" value={toDirect.length} tone={toDirect.length ? "warning" : "success"} icon={<Users className="size-5" />} hint={`مكسب التحول ${compact(toDirect.reduce((s, r) => s + r.profitGap, 0))}`} />
          <StatCard label="الشركاء المقارنون" value={d.rows.length} tone="info" icon={<Scale className="size-5" />} hint={`${periodText(d.from, d.to)}`} />
        </div>
      )}
      {data.isPending ? <Skeleton className="h-60" /> : (d?.rows ?? []).length === 0 ? <Card><EmptyState icon={<Scale className="size-6" />} title="لا شركاء في الفترة" /></Card> : (
        <DataTable columns={channelColumns} rows={d!.rows} rowKey={(r) => r.partnerId} total={d!.rows.length} page={1} pageSize={Math.max(d!.rows.length, 1)} onPageChange={() => {}}
          onRowOpen={setSelected} exportName="channel-comparison" quickSearch={false} />
      )}
      <Drawer open={!!selected} onClose={() => setSelected(null)} size="lg" title={selected?.partnerName ?? ""}
        subtitle={selected && `${selected.territoryName ?? "بلا منطقة"} · مسحوبات بسعر القائمة ${amount(selected.grossSales)} · تكلفة البضاعة ${amount(selected.cogs)}`}>
        {selected && <ChannelDecision r={selected} />}
      </Drawer>
    </div>
  );
}

const winnerInfo: Record<ChannelCostRow["winner"], { tone: "green" | "amber" | "slate"; box: string }> = {
  Partner: { tone: "green", box: "bg-success-soft text-success" },
  Direct: { tone: "amber", box: "bg-warning-soft text-warning" },
  Even: { tone: "slate", box: "bg-surface-alt text-fg" },
  None: { tone: "slate", box: "bg-surface-alt text-muted" },
};

/** قرار القناة لشريك (في اللوحة الجانبية): الحكم بالرقم، ثم الخياران مفصّلين بنداً بنداً وصافي ربح كل منهما. */
function ChannelDecision({ r }: { r: ChannelCostRow }) {
  const w = winnerInfo[r.winner];
  const max = Math.max(Math.abs(r.netProfit), Math.abs(r.directNetProfit), 1);
  return (
      <div className="space-y-4">
        <p className={`flex items-start gap-2 rounded-lg px-3 py-2.5 text-sm font-semibold ${w.box}`}>
          <Trophy className="mt-0.5 size-4 shrink-0" />{r.decision}
        </p>
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <OptionTable title={`خيار ${r.kind === "Agent" ? "الوكيل" : "الموزع"} (فعلي)`} lines={r.partnerOption} net={r.netProfit} max={max} highlight={r.winner === "Partner"} />
          <OptionTable title={`خيار مناديب الشركة (${r.repsToHire} مندوب)`} lines={r.directOption} net={r.directNetProfit} max={max} highlight={r.winner === "Direct"} />
        </div>
        <p className="text-[11px] text-faint">أساس خيار المناديب: {r.basis} · الحجم يتطلب {fmtNumber(r.repsNeeded, 1)} مندوب بمتوسط إنتاجية المناديب الحالية</p>
      </div>
  );
}

function OptionTable({ title, lines, net, max, highlight }: { title: string; lines: OptionLine[]; net: number; max: number; highlight: boolean }) {
  const total = lines.reduce((s, l) => s + l.amount, 0);
  return (
    <div className={`rounded-lg ring-1 ${highlight ? "ring-success/40" : "ring-line"}`}>
      <p className={`flex items-center justify-between rounded-t-lg px-3 py-2 text-sm font-semibold ${highlight ? "bg-success-soft text-success" : "bg-surface-alt"}`}>
        {title}{highlight && <Check className="size-4" />}
      </p>
      <table className="w-full text-[13px]">
        <tbody>
          {lines.map((l) => (
            <tr key={l.key} className="border-t border-line" title={l.basis}>
              <td className="px-3 py-1.5"><span className="block">{l.name}</span><span className="block truncate text-[11px] text-faint">{l.basis}</span></td>
              <td className="px-3 py-1.5 text-end tabular-nums text-danger/80">{amount(-l.amount)}</td>
            </tr>
          ))}
          <tr className="border-t border-line bg-surface-alt/60 font-semibold">
            <td className="px-3 py-1.5">إجمالي تكاليف القناة</td>
            <td className="px-3 py-1.5 text-end tabular-nums">{amount(-total)}</td>
          </tr>
          <tr className="border-t border-line font-bold">
            <td className="px-3 py-2">صافي الربح للشركة</td>
            <td className={`px-3 py-2 text-end tabular-nums ${net < 0 ? "text-danger" : "text-success"}`}>{amount(net)}</td>
          </tr>
        </tbody>
      </table>
      <div className="px-3 pb-3">
        <div className="h-1.5 overflow-hidden rounded-full bg-surface-alt"><div className={`h-full rounded-full ${net < 0 ? "bg-danger" : "bg-success"}`} style={{ width: `${Math.max(2, (Math.abs(net) / max) * 100)}%` }} /></div>
      </div>
    </div>
  );
}
