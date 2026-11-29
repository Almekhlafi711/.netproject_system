import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { CalendarCheck2, CalendarClock, CalendarPlus, CalendarRange, FilePen, Route, UserX } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { useWorkspace } from "../../workspace/workspace";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { initials } from "../messages/messages-api";
import { customersApi } from "../customers/customers-api";
import { isoDate, periodLabels, planningApi, shortDate, statusInfo, weekStartOf, type PlanPeriod, type PlanStatus, type PlanSummary } from "./planning-api";

/** فتح محرر الخطة في تبويب خاص بها. */
export function useOpenPlan() {
  const { open } = useWorkspace();
  return (p: { id: string; title: string }) => open({ key: `planning.plan:${p.id}`, screen: "planning.plan", title: p.title, params: { id: p.id } });
}

/**
 * خطط السير (FR-06): تغطية الأسبوع الحالي (من لديه خطة ومن لا)، ثم قائمة الخطط بحالاتها.
 * ما ينتظر الاعتماد يظهر أولاً دائماً.
 */
export function PlansScreen() {
  const { user } = useAuth();
  const openPlan = useOpenPlan();
  const canManage = can(user, Permissions.planning.manage);
  const [status, setStatus] = useState<PlanStatus | "">("");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState<{ repId?: string } | null>(null);

  useShortcut(Shortcuts.new, () => setCreating({}), { enabled: canManage });

  const overview = useQuery({ queryKey: ["planning", "overview"], queryFn: planningApi.overview });
  const plans = useQuery({ queryKey: ["planning", "plans", status, page], queryFn: () => planningApi.plans({ page, status }), placeholderData: (p) => p });
  const o = overview.data;
  const uncovered = o?.reps.filter((r) => !r.hasPlan).length ?? 0;

  const columns: Column<PlanSummary>[] = [
    {
      key: "title", header: "الخطة", value: (p) => p.title,
      render: (p) => (
        <div className="flex items-center gap-3">
          <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-[var(--sr-section-planning)]/10 text-[var(--sr-section-planning)]"><Route className="size-4" /></span>
          <div className="min-w-0">
            <p className="truncate font-semibold">{p.title}</p>
            <p className="text-xs text-faint">{periodLabels[p.period]} · أعدّها {p.preparedByName}</p>
          </div>
        </div>
      ),
    },
    { key: "rep", header: "المندوب", value: (p) => p.repName, render: (p) => <span className="text-sm">{p.repName}</span> },
    { key: "range", header: "الفترة", value: (p) => p.startDate, render: (p) => <span className="text-sm text-muted">{p.startDate === p.endDate ? shortDate(p.startDate) : `${shortDate(p.startDate)} ← ${shortDate(p.endDate)}`}</span> },
    { key: "stops", header: "الزيارات", value: (p) => p.stopsCount, render: (p) => <span className="text-sm"><b className="tabular-nums">{p.stopsCount}</b> <span className="text-faint">في {p.activeDays} يوم · {p.customersCount} عميل</span></span> },
    {
      key: "status", header: "الحالة", value: (p) => statusInfo[p.status].label,
      render: (p) => (
        <span className="flex items-center gap-2">
          <Badge tone={statusInfo[p.status].tone} dot>{statusInfo[p.status].label}</Badge>
          {p.canApprove && <span className="animate-pop rounded-full bg-warning px-1.5 text-[10px] font-bold text-white">بانتظارك</span>}
        </span>
      ),
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="خطط السير" breadcrumb={["التخطيط", "خطط السير"]} icon={<CalendarRange className="size-5" />}
        subtitle={o ? `أسبوع ${shortDate(o.weekStart)} ← ${shortDate(o.weekEnd)}` : undefined}
        actions={canManage && <Button variant="primary" icon={<CalendarPlus className="size-4" />} onClick={() => setCreating({})} title="F2">خطة جديدة</Button>} />

      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="بانتظار الاعتماد" value={o?.pendingApproval ?? 0} icon={<CalendarClock className="size-5" />} tone="warning" onClick={() => { setStatus("PendingApproval"); setPage(1); }} />
        <StatCard className="stagger" style={stagger(1)} label="منشورة للمناديب" value={o?.published ?? 0} icon={<CalendarCheck2 className="size-5" />} tone="success" onClick={() => { setStatus("Published"); setPage(1); }} />
        <StatCard className="stagger" style={stagger(2)} label="مسودات" value={o?.drafts ?? 0} icon={<FilePen className="size-5" />} onClick={() => { setStatus("Draft"); setPage(1); }} />
        <StatCard className="stagger" style={stagger(3)} label="مناديب بلا خطة هذا الأسبوع" value={uncovered} hint={uncovered ? "يعملون دون توجيه" : "التغطية كاملة"} icon={<UserX className="size-5" />} tone={uncovered ? "danger" : "success"} />
      </div>

      {/* تغطية الأسبوع: بطاقة لكل مندوب، والنقر على من ليس لديه خطة يبدأ إنشاءها */}
      <div className="rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
        <p className="mb-3 text-sm font-bold">تغطية هذا الأسبوع</p>
        <div className="flex flex-wrap gap-2">
          {overview.isPending && [0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-14 w-48 !rounded-xl" />)}
          {o?.reps.map((r, k) => {
            const tone = !r.hasPlan ? "ring-danger/40 bg-danger-soft/40" : r.status === "Published" ? "ring-success/40 bg-success-soft/50" : "ring-warning/40 bg-warning-soft/50";
            return (
              <button key={r.repId} style={stagger(k)}
                onClick={() => (r.planId ? openPlan({ id: r.planId, title: `خطة ${r.name}` }) : canManage && setCreating({ repId: r.repId }))}
                className={`stagger lift flex items-center gap-3 rounded-xl px-3 py-2 text-start ring-1 ${tone}`}>
                <span className="grid size-9 place-items-center rounded-full bg-surface text-xs font-bold text-primary ring-1 ring-line">{initials(r.name)}</span>
                <span>
                  <b className="block text-sm">{r.name}</b>
                  <span className="text-xs text-muted">{r.hasPlan ? `${statusInfo[r.status!].label} · ${r.stops} زيارة` : canManage ? "بلا خطة — انقر للإنشاء" : "بلا خطة"}</span>
                </span>
              </button>
            );
          })}
        </div>
      </div>

      <Tabs active={status} onChange={(s) => { setStatus(s); setPage(1); }} tabs={[
        { key: "", label: "الكل" },
        { key: "PendingApproval", label: "بانتظار الاعتماد", count: o?.pendingApproval },
        { key: "Published", label: "منشورة" },
        { key: "Draft", label: "مسودات" },
        { key: "Returned", label: "معادة" },
      ]} />

      <DataTable columns={columns} rows={plans.data?.items} rowKey={(p) => p.id} total={plans.data?.totalCount} page={page} pageSize={20}
        onPageChange={setPage} isLoading={plans.isPending} error={plans.error ? errorMessage(plans.error) : null}
        onRowOpen={openPlan} emptyText="لا خطط." exportName="route-plans" />

      <CreatePlanModal state={creating} onClose={() => setCreating(null)} onCreated={(id, title) => openPlan({ id, title })} />
    </section>
  );
}

function CreatePlanModal({ state, onClose, onCreated }: { state: { repId?: string } | null; onClose: () => void; onCreated: (id: string, title: string) => void }) {
  const [form, setForm] = useState({ repId: "", period: "Weekly" as PlanPeriod, startDate: weekStartOf(isoDate(new Date())), title: "" });
  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: !!state });

  useEffect(() => {
    if (state) setForm({ repId: state.repId ?? "", period: "Weekly", startDate: weekStartOf(isoDate(new Date())), title: "" });
  }, [state]);

  const save = useAction({
    run: () => planningApi.create({ repId: form.repId, period: form.period, startDate: form.startDate, title: form.title || null }),
    success: () => ["أُنشئت الخطة", "أضف الزيارات من عملاء المندوب ثم ارفعها."],
    failure: "تعذر الإنشاء",
    invalidate: [["planning"]],
    onSuccess: (id) => {
      const rep = reps.data?.find((r) => r.repId === form.repId);
      onCreated(id, form.title || `خطة ${rep?.name ?? ""}`);
      onClose();
    },
  });

  return (
    <FormModal open={!!state} onClose={onClose} title="خطة سير جديدة" submitLabel="إنشاء وفتح المحرر"
      submitting={save.isPending} canSubmit={!!form.repId} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        <Field label="المندوب" required>
          <SelectInput value={form.repId} onChange={(e) => setForm((f) => ({ ...f, repId: e.target.value }))} placeholder="اختر"
            options={(reps.data ?? []).map((r) => ({ value: r.repId, label: `${r.name} (${r.customers} عميل)` }))} />
        </Field>
        <Field label="نوع الخطة">
          <div className="grid grid-cols-3 gap-2">
            {(Object.keys(periodLabels) as PlanPeriod[]).map((p) => (
              <button key={p} type="button" onClick={() => setForm((f) => ({ ...f, period: p, startDate: p === "Weekly" ? weekStartOf(f.startDate) : f.startDate }))}
                className={`rounded-xl py-2.5 text-sm ring-1 transition ${form.period === p ? "bg-primary-soft font-bold text-primary ring-2 ring-primary" : "ring-line hover:bg-surface-alt"}`}>
                {periodLabels[p]}
              </button>
            ))}
          </div>
        </Field>
        <Field label={form.period === "Monthly" ? "الشهر" : "تاريخ البداية"} hint={form.period === "Weekly" ? "الأسبوع يبدأ السبت" : form.period === "Monthly" ? "تشمل الخطة الشهر كاملاً" : undefined}>
          <TextInput type="date" dir="ltr" value={form.startDate} onChange={(e) => setForm((f) => ({ ...f, startDate: f.period === "Weekly" ? weekStartOf(e.target.value) : e.target.value }))} />
        </Field>
        <Field label="عنوان الخطة" hint="اختياري — يُولَّد تلقائياً"><TextInput value={form.title} onChange={(e) => setForm((f) => ({ ...f, title: e.target.value }))} /></Field>
      </div>
    </FormModal>
  );
}
