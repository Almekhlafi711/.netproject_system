import { useState, useMemo } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { BellRing, CheckCheck, Footprints, MapPinOff, Route, ShieldAlert, ShieldCheck, Target, Timer } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, SearchInput, TextInput } from "../../components/ui/fields";
import { Segmented } from "../../components/ui/segmented";
import { useAuth } from "../../lib/auth";
import { fmtDate, toIso, fmtRelative } from "../../lib/format";
import { Drawer } from "../../components/ui/overlay";
import { FilterChips } from "../../components/ui/filter-chips";
import { confirmAction } from "../../components/ui/confirm";
import { forEachLimit } from "../../lib/pool";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { formatDateTime } from "../archive/archive-api";
import { useOpenCustomer } from "../customers/customers-screen";
import { useOpenTrip } from "./live-map-screen";
import { alertInfo, clock, fieldApi, minutesText, outcomeInfo, type Alert, type TripSummary, type Visit } from "./field-api";


/** سجل الرحلات (FR-21): مسافة كل رحلة وزياراتها والتزامها بالخطة واستثناءاتها. */
export function TripsScreen() {
  const { user } = useAuth();
  const own = user?.scopeLevel === "Own";
  const openTrip = useOpenTrip();
  const [page, setPage] = useState(1);
  const [from, setFrom] = useState(toIso(new Date(Date.now() - 13 * 86_400_000)));
  const [to, setTo] = useState(toIso(new Date()));
  const trips = useQuery({ queryKey: ["field", "trips", page, from, to], queryFn: () => fieldApi.trips({ page, from, to }), placeholderData: (p) => p });

  const items = trips.data?.items ?? [];
  const columns: Column<TripSummary>[] = [
    {
      key: "date", header: "اليوم", value: (t) => t.date,
      render: (t) => (
        <span className="whitespace-nowrap">
          <b className="block">{fmtDate(t.date)}</b>
          <span className="text-xs text-muted">{clock(t.startedAtUtc)} ← {t.closedAtUtc ? clock(t.closedAtUtc) : <Badge tone="green" dot>جارية</Badge>}</span>
        </span>
      ),
    },
    { key: "rep", header: "المندوب", value: (t) => t.repName, hidden: own, render: (t) => <span className="text-sm">{t.repName}</span> },
    { key: "km", header: "المسافة", value: (t) => t.distanceKm, render: (t) => <span className="font-mono text-sm tabular-nums">{t.distanceKm} كم</span> },
    { key: "visits", header: "الزيارات", value: (t) => t.visits, render: (t) => <span className="text-sm"><b>{t.visits}</b> <span className="text-faint">({t.plannedVisited}/{t.plannedStops} مخطط)</span></span> },
    {
      key: "adherence", header: "الالتزام", value: (t) => t.adherencePercent ?? "",
      render: (t) => t.adherencePercent == null ? <span className="text-faint">—</span> : (
        <div className="flex min-w-24 items-center gap-2">
          <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-surface-alt">
            <span className={`block h-full rounded-full ${t.adherencePercent >= 80 ? "bg-success" : t.adherencePercent >= 50 ? "bg-warning" : "bg-danger"}`} style={{ width: `${t.adherencePercent}%` }} />
          </span>
          <b className="w-10 text-end text-xs tabular-nums">{t.adherencePercent}%</b>
        </div>
      ),
    },
    { key: "ex", header: "استثناءات", value: (t) => t.exceptions, render: (t) => (t.exceptions ? <Badge tone="red">{t.exceptions}</Badge> : <span className="text-faint">0</span>) },
  ];

  const avg = (f: (t: TripSummary) => number | null) => {
    const vals = items.map(f).filter((v): v is number => v != null);
    return vals.length ? Math.round(vals.reduce((a, b) => a + b, 0) / vals.length) : 0;
  };

  return (
    <section className="space-y-5">
      <PageHeader title="الرحلات" breadcrumb={["التتبع الميداني", "الرحلات"]} icon={<Footprints className="size-5" />} subtitle="كل رحلة بمسارها الفعلي من نقاط التتبع — افتحها لإعادة تشغيل المسار" />
      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="رحلات الفترة" value={trips.data?.totalCount ?? 0} icon={<Footprints className="size-5" />} />
        <StatCard className="stagger" style={stagger(1)} label="متوسط المسافة" value={`${avg((t) => t.distanceKm)} كم`} icon={<Route className="size-5" />} tone="info" />
        <StatCard className="stagger" style={stagger(2)} label="متوسط الالتزام بالخطة" value={`${avg((t) => t.adherencePercent)}%`} icon={<Target className="size-5" />} tone="success" />
        <StatCard className="stagger" style={stagger(3)} label="استثناءات" value={items.reduce((s, t) => s + t.exceptions, 0)} icon={<ShieldAlert className="size-5" />} tone="danger" />
      </div>
      <DataTable columns={columns} rows={trips.data?.items} rowKey={(t) => t.id} total={trips.data?.totalCount} page={page} pageSize={20}
        onPageChange={setPage} isLoading={trips.isPending} error={trips.error ? errorMessage(trips.error) : null}
        onRowOpen={(t) => openTrip({ id: t.id, title: `رحلة ${t.repName} ${t.date}` })} emptyText="لا رحلات في الفترة." exportName="trips"
        filters={<div className="flex items-center gap-2">
          <TextInput type="date" value={from} max={to} onChange={(e) => { setFrom(e.target.value); setPage(1); }} aria-label="من تاريخ" className="w-40" />
          <span className="text-faint">←</span>
          <TextInput type="date" value={to} min={from} onChange={(e) => { setTo(e.target.value); setPage(1); }} aria-label="إلى تاريخ" className="w-40" />
        </div>} />
    </section>
  );
}

/** الزيارات (FR-19): كل زيارة بنتيجة التحقق الجغرافي ومدتها ونتيجتها، مع فلتر الاستثناءات (BR-11). */
export function VisitsScreen() {
  const { user } = useAuth();
  const own = user?.scopeLevel === "Own";
  const openCustomer = useOpenCustomer();
  const [page, setPage] = useState(1);
  const [exceptionsOnly, setExceptionsOnly] = useState(false);
  const [search, setSearch] = useState("");
  const [submitted, setSubmitted] = useState("");
  const from = toIso(new Date(Date.now() - 29 * 86_400_000));
  const stats = useQuery({ queryKey: ["field", "visit-stats", from], queryFn: () => fieldApi.visitStats({ from }) });
  const visits = useQuery({
    queryKey: ["field", "visits", page, exceptionsOnly, submitted],
    queryFn: () => fieldApi.visits({ page, exceptionsOnly, search: submitted, from }),
    placeholderData: (p) => p,
  });

  const columns: Column<Visit>[] = [
    { key: "at", header: "الوصول", value: (v) => v.checkInAtUtc, render: (v) => <span className="text-sm text-muted">{formatDateTime(v.checkInAtUtc)}</span> },
    { key: "customer", header: "العميل", value: (v) => v.customerName, render: (v) => <span><b className="text-sm">{v.customerName}</b> {!v.planned && <Badge tone="violet">غير مخططة</Badge>}</span> },
    { key: "rep", header: "المندوب", value: (v) => v.repName, hidden: own, mobile: false, render: (v) => <span className="text-sm">{v.repName}</span> },
    {
      key: "geo", header: "التحقق الجغرافي", value: (v) => (v.withinGeofence ? "داخل" : "خارج"),
      render: (v) => v.withinGeofence && !v.isMockedLocation
        ? <span className="inline-flex items-center gap-1 text-xs font-semibold text-success"><ShieldCheck className="size-3.5" />داخل النطاق · {Math.round(v.distanceMeters)} م</span>
        : <span className="inline-flex flex-col text-xs"><span className="inline-flex items-center gap-1 font-semibold text-danger"><MapPinOff className="size-3.5" />{v.isMockedLocation ? "موقع محاكى" : `خارج النطاق · ${Math.round(v.distanceMeters)} م`}</span><span className="text-muted">«{v.exceptionReason}»</span></span>,
    },
    { key: "duration", header: "المدة", value: (v) => v.durationMinutes ?? "", render: (v) => <span className="text-sm">{v.status === "Open" ? <Badge tone="green" dot>جارية</Badge> : minutesText(v.durationMinutes)}</span> },
    { key: "outcome", header: "النتيجة", value: (v) => (v.outcome ? outcomeInfo[v.outcome].label : ""), render: (v) => v.outcome ? <span className="rounded-full px-2 py-0.5 text-[11px] font-bold text-white" style={{ background: outcomeInfo[v.outcome].color }}>{outcomeInfo[v.outcome].label}</span> : <span className="text-faint">—</span> },
  ];

  const s = stats.data;
  return (
    <section className="space-y-5">
      <PageHeader title="الزيارات" breadcrumb={["التتبع الميداني", "الزيارات"]} icon={<CheckCheck className="size-5" />} subtitle="آخر 30 يوماً · كل زيارة مقارنة بالنطاق الجغرافي للعميل" />
      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="الزيارات" value={s?.total ?? 0} hint={`${s?.planned ?? 0} مخططة · ${s?.unplanned ?? 0} غير مخططة`} icon={<CheckCheck className="size-5" />} />
        <StatCard className="stagger" style={stagger(1)} label="استثناءات النطاق" value={s?.exceptions ?? 0} hint={s?.total ? `${Math.round((s.exceptions / s.total) * 100)}% من الزيارات` : undefined} icon={<MapPinOff className="size-5" />} tone="danger" onClick={() => { setExceptionsOnly(true); setPage(1); }} />
        <StatCard className="stagger" style={stagger(2)} label="متوسط مدة الزيارة" value={minutesText(s?.averageMinutes != null ? Math.round(s.averageMinutes) : null)} icon={<Timer className="size-5" />} tone="info" />
        <div className="stagger rounded-xl bg-surface p-4 shadow-card ring-1 ring-line" style={stagger(3)}>
          <p className="mb-2 text-xs font-medium text-muted">نتائج الزيارات</p>
          <div className="flex h-3 overflow-hidden rounded-full bg-surface-alt">
            {s?.byOutcome.map((o) => <span key={o.outcome} title={`${outcomeInfo[o.outcome].label}: ${o.count}`} style={{ width: `${(o.count / Math.max(1, s.total)) * 100}%`, background: outcomeInfo[o.outcome].color }} />)}
          </div>
          <div className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted">
            {s?.byOutcome.map((o) => <span key={o.outcome} className="flex items-center gap-1"><span className="size-2 rounded-full" style={{ background: outcomeInfo[o.outcome].color }} />{outcomeInfo[o.outcome].label} {o.count}</span>)}
          </div>
        </div>
      </div>
      <DataTable columns={columns} rows={visits.data?.items} rowKey={(v) => v.id} total={visits.data?.totalCount} page={page} pageSize={20}
        onPageChange={setPage} isLoading={visits.isPending} error={visits.error ? errorMessage(visits.error) : null}
        onRowOpen={(v) => openCustomer({ id: v.customerId, name: v.customerName })} emptyText="لا زيارات." exportName="visits" quickSearch={false}
        filters={<>
          <Segmented aria-label="نوع الزيارات" value={exceptionsOnly ? "ex" : "all"} onChange={(k) => { setExceptionsOnly(k === "ex"); setPage(1); }}
            options={[{ value: "all", label: "كل الزيارات" }, { value: "ex", label: "الاستثناءات", count: s?.exceptions }]} />
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={setSearch} placeholder="العميل أو المندوب…" onSubmit={() => { setSubmitted(search); setPage(1); }} /></div>
        </>} />
    </section>
  );
}

/** مركز التنبيهات الميدانية (FR-20): كل تنبيه بخطورته، والاطلاع عليه يُسجَّل باسم من اطلع. */
/** مجموعة تنبيهات متكررة: النوع نفسه للمندوب نفسه عند العميل نفسه. */
interface AlertGroup { key: string; type: string; severity: Alert["severity"]; repId: string; repName: string; latest: Alert; items: Alert[]; open: number }

/** كل التنبيهات المفتوحة (صفحات متتالية حتى تكتمل)، أو أحدث 200 في «الكل». */
async function loadAlerts(onlyOpen: boolean): Promise<{ items: Alert[]; total: number }> {
  const first = await fieldApi.alerts({ page: 1, pageSize: 200, unacknowledged: onlyOpen || undefined });
  const items = [...first.items];
  for (let page = 2; onlyOpen && items.length < first.totalCount && page <= 10; page++) {
    items.push(...(await fieldApi.alerts({ page, pageSize: 200, unacknowledged: true })).items);
  }
  return { items, total: first.totalCount };
}

function groupAlerts(items: Alert[]): AlertGroup[] {
  const map = new Map<string, AlertGroup>();
  for (const a of items) {
    const key = `${a.type}|${a.repId}|${a.customerId ?? a.message}`;
    const g = map.get(key);
    if (g) {
      g.items.push(a);
      if (!a.acknowledged) g.open++;
      if (a.occurredAtUtc > g.latest.occurredAtUtc) g.latest = a;
    } else {
      map.set(key, { key, type: a.type, severity: a.severity, repId: a.repId, repName: a.repName, latest: a, items: [a], open: a.acknowledged ? 0 : 1 });
    }
  }
  const weight = { Critical: 0, Warning: 1, Info: 2 } as const;
  return [...map.values()].sort((x, y) => weight[x.severity] - weight[y.severity] || y.items.length - x.items.length);
}

/**
 * التنبيهات الميدانية (FR-20): المتكرر يُجمع في سطر واحد (خارج النطاق ×15 عند العميل نفسه) بدل بطاقة لكل مرة،
 * فيرى المشرف المشكلات الحقيقية القليلة لا مئات الإشعارات. الاطلاع على المجموعة كلها بنقرة، والتفصيل عند الطلب.
 */
export function AlertsScreen() {
  const openTrip = useOpenTrip();
  const [tab, setTab] = useState<"open" | "all">("open");
  const [type, setType] = useState("");
  const [selected, setSelectedGroup] = useState<AlertGroup | null>(null);
  const [allTimes, setAllTimes] = useState(false);
  const setSelected = (g: AlertGroup | null) => { setSelectedGroup(g); setAllTimes(false); };
  const alerts = useQuery({ queryKey: ["field", "alerts", "grouped", tab], queryFn: () => loadAlerts(tab === "open") });
  const ackMany = useAction({
    run: (ids: string[]) => forEachLimit(ids, 6, (id) => fieldApi.acknowledge(id)),
    success: (n) => `سُجل الاطلاع على ${n} تنبيهاً`,
    failure: "تعذر تسجيل الاطلاع",
    invalidate: [["field"]],
    onSuccess: () => setSelected(null),
  });

  const groups = useMemo(() => groupAlerts(alerts.data?.items ?? []), [alerts.data]);
  const byType = useMemo(() => Object.entries(Object.groupBy(groups, (g) => g.type)).map(([t, gs]) => ({ type: t, count: (gs ?? []).reduce((n, g) => n + g.items.length, 0) })), [groups]);
  const shown = groups.filter((g) => !type || g.type === type);
  const openIds = (list: AlertGroup[]) => list.flatMap((g) => g.items.filter((a) => !a.acknowledged).map((a) => a.id));
  const total = alerts.data?.items.length ?? 0;

  const columns: Column<AlertGroup>[] = [
    { key: "type", header: "التنبيه", value: (g) => alertInfo[g.type]?.label ?? g.type, render: (g) => <Badge tone={alertInfo[g.type]?.tone ?? "amber"}>{alertInfo[g.type]?.label ?? g.type}</Badge> },
    { key: "rep", header: "المندوب", value: (g) => g.repName, render: (g) => <b>{g.repName}</b> },
    { key: "what", header: "التفصيل", value: (g) => g.latest.message, mobile: false, render: (g) => <span className="line-clamp-2 max-w-md text-sm text-muted" title={g.latest.message}>{g.latest.message}</span> },
    {
      key: "count", header: "التكرار", value: (g) => g.items.length,
      render: (g) => <span className="tabular-nums"><b className={g.items.length > 3 ? "text-warning" : ""}>×{g.items.length}</b>{g.open > 0 && g.open < g.items.length && <span className="block text-[11px] text-muted">{g.open} مفتوح</span>}</span>,
    },
    { key: "last", header: "آخر مرة", value: (g) => g.latest.occurredAtUtc, render: (g) => <span className="whitespace-nowrap text-xs text-muted">{fmtRelative(g.latest.occurredAtUtc)}</span> },
    {
      key: "act", header: "", isAction: true,
      render: (g) => g.open > 0 && (
        <Button size="sm" icon={<CheckCheck className="size-3.5" />} loading={ackMany.isPending && ackMany.variables?.[0] === openIds([g])[0]}
          onClick={() => ackMany.mutate(openIds([g]))}>{g.open > 1 ? `تم الاطلاع (${g.open})` : "تم الاطلاع"}</Button>
      ),
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="التنبيهات الميدانية" breadcrumb={["التتبع الميداني", "التنبيهات"]} icon={<BellRing className="size-5" />}
        subtitle="خارج النطاق، موقع محاكى، تأخر عن زيارة، انحراف عن المسار — تصل لحظياً للمشرف، والمتكرر منها مجموع في سطر"
        actions={tab === "open" && total > 1 && (
          <Button icon={<CheckCheck className="size-4" />} loading={ackMany.isPending}
            onClick={async () => {
              const ids = openIds(shown);
              if (await confirmAction({ title: `تسجيل الاطلاع على ${ids.length} تنبيهاً`, message: type ? `كل تنبيهات «${alertInfo[type]?.label ?? type}» المفتوحة.` : "كل التنبيهات المفتوحة المعروضة.", confirmLabel: "تسجيل الاطلاع" }))
                ackMany.mutate(ids);
            }}>تم الاطلاع على المعروض</Button>
        )} />

      {alerts.isPending ? <Skeleton className="h-64 !rounded-xl" /> : total === 0 ? (
        <Card><EmptyState icon={<CheckCheck className="size-6" />} title="لا تنبيهات" description="الفريق يعمل ضمن القواعد." /></Card>
      ) : (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
            <StatCard label={tab === "open" ? "تنبيهات مفتوحة" : "أحدث التنبيهات"} value={total} tone="warning" icon={<BellRing className="size-5" />} hint={`في ${groups.length} حالة متكررة`} />
            <StatCard label="حرجة" value={groups.filter((g) => g.severity === "Critical").reduce((n, g) => n + g.items.length, 0)} tone="danger" icon={<ShieldAlert className="size-5" />} hint="موقع محاكى أو قفزة مستحيلة" />
            <StatCard label="المناديب المعنيون" value={new Set(groups.map((g) => g.repId)).size} tone="info" icon={<Footprints className="size-5" />} />
          </div>
          <FilterChips allLabel="كل الأنواع" total={total} value={type} onChange={setType}
            options={byType.map((t) => ({ value: t.type, label: alertInfo[t.type]?.label ?? t.type, count: t.count }))} />
          <DataTable columns={columns} rows={shown} rowKey={(g) => g.key} total={shown.length} page={1} pageSize={Math.max(shown.length, 1)} onPageChange={() => {}}
            onRowOpen={setSelected} exportName="field-alerts" emptyText="لا تنبيهات من هذا النوع."
            filters={<Segmented aria-label="التنبيهات" value={tab} onChange={(v) => { setTab(v); setType(""); }}
              options={[{ value: "open", label: "بانتظار الاطلاع" }, { value: "all", label: "الأحدث (الكل)" }]} />} />
        </>
      )}

      <Drawer open={!!selected} onClose={() => setSelected(null)} title={selected ? `${alertInfo[selected.type]?.label ?? selected.type} ×${selected.items.length}` : ""}
        subtitle={selected?.repName}
        footer={selected && selected.open > 0 && (
          <Button variant="primary" icon={<CheckCheck className="size-4" />} loading={ackMany.isPending} onClick={() => ackMany.mutate(openIds([selected]))}>تم الاطلاع على الكل ({selected.open})</Button>
        )}>
        {selected && (
          <div className="space-y-4">
            <p className="rounded-lg bg-surface-alt p-3 text-sm">{selected.latest.message}</p>
            <ol className="relative space-y-3 border-s-2 border-line ps-4">
              {[...selected.items].sort((x, y) => y.occurredAtUtc.localeCompare(x.occurredAtUtc)).slice(0, allTimes ? undefined : 20).map((a) => (
                <li key={a.id} className="relative text-sm">
                  <span className={`absolute -start-[1.4rem] top-1.5 size-2.5 rounded-full ${a.acknowledged ? "bg-faint" : "bg-warning"}`} />
                  <span className="flex flex-wrap items-center justify-between gap-2">
                    <span className="tabular-nums">{formatDateTime(a.occurredAtUtc)}</span>
                    {a.tripId && <button type="button" onClick={() => openTrip({ id: a.tripId!, title: `رحلة ${a.repName}` })} className="text-xs font-semibold text-primary hover:underline">الرحلة</button>}
                  </span>
                  <span className="text-xs text-muted">{a.acknowledged ? `اطلع عليه ${a.acknowledgedByName}` : "مفتوح"}</span>
                </li>
              ))}
            </ol>
            {!allTimes && selected.items.length > 20 && (
              <Button size="sm" variant="ghost" onClick={() => setAllTimes(true)}>عرض كل المرات ({selected.items.length})</Button>
            )}
          </div>
        )}
      </Drawer>
    </section>
  );
}
