import { useEffect, useState } from "react";
import { Pencil, Plus, Power, UserRoundCog, Users } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAction } from "../../lib/use-action";
import { useAuth } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { PageHeader, StatusPill } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { confirmAction } from "../../components/ui/confirm";
import { orgApi, type Team } from "./org-api";
import { useBranchOptions, useTeams, useTerritories } from "./org-queries";

// فرق المبيعات (FR-01): إنشاء وتعديل وإيقاف. توزيع المناديب على الفرق وتكليف المشرفين في شاشة «توزيع الفرق والمشرفين»
// (قرار مدير المبيعات)، وهنا يُعرض المشرف وعدد المناديب كما هم فعلاً.

export function TeamsScreen() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const canManage = can(user, Permissions.organization.manage);
  const canStaff = can(user, Permissions.organization.teamsAssign);
  const teams = useTeams();
  const [editing, setEditing] = useState<Team | "new" | null>(null);
  const deactivate = useAction({
    run: (t: Team) => orgApi.deactivateTeam(t.id),
    success: "أُوقف الفريق",
    failure: "تعذر الإيقاف",
    invalidate: [["org"]],
  });
  const list = teams.data?.items ?? [];

  return (
    <section className="space-y-5">
      <PageHeader title="فرق المبيعات" breadcrumb={["الهيكل التنظيمي", "فرق المبيعات"]} icon={<Users className="size-5" />}
        subtitle="كل فريق بقيادة مشرف ميداني وهو نطاق بياناته: يرى مناديب فريقه وعملاءهم ويعتمد طلباتهم في المستوى الأول."
        actions={(
          <>
            {canStaff && <Button icon={<UserRoundCog className="size-4" />} onClick={() => open({ key: "org.staffing", screen: "org.staffing", title: "توزيع الفرق والمشرفين" })}>توزيع المناديب والمشرفين</Button>}
            {canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setEditing("new")}>فريق جديد</Button>}
          </>
        )} />

      {teams.isPending ? <Skeleton className="h-40 !rounded-xl" /> : (
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
          {list.map((t, i) => (
            <Card key={t.id} className={`stagger ${t.isActive ? "" : "opacity-60"}`} style={stagger(i)}>
              <div className="flex items-start justify-between gap-3">
                <div>
                  <p className="flex items-center gap-2 text-lg font-bold">{t.name}<span className="font-mono text-xs text-faint">{t.code}</span></p>
                  <p className="text-sm text-muted">{t.branchName}{t.territoryName && ` · ${t.territoryName}`}</p>
                </div>
                <StatusPill active={t.isActive} inactiveText="موقوف" />
              </div>
              <div className="mt-4 grid grid-cols-2 gap-3 rounded-xl bg-surface-alt p-3 text-sm">
                <div><p className="text-xs text-muted">المشرف</p>{t.supervisorName ? <b>{t.supervisorName}</b> : <Badge tone="amber">بلا مشرف</Badge>}</div>
                <div><p className="text-xs text-muted">المناديب</p><b className="text-xl tabular-nums">{t.repsCount}</b></div>
              </div>
              {canManage && t.isActive && (
                <div className="mt-4 flex gap-2 border-t border-line pt-3">
                  <Button size="sm" icon={<Pencil className="size-3.5" />} onClick={() => setEditing(t)}>تعديل</Button>
                  <Button size="sm" variant="danger" icon={<Power className="size-3.5" />}
                    onClick={async () => (await confirmAction({ title: `إيقاف فريق «${t.name}»`, message: "يُشترط أن يكون الفريق بلا أعضاء.", confirmLabel: "إيقاف", danger: true })) && deactivate.mutate(t)}>إيقاف</Button>
                </div>
              )}
            </Card>
          ))}
        </div>
      )}
      <TeamModal value={editing} onClose={() => setEditing(null)} />
    </section>
  );
}

function TeamModal({ value, onClose }: { value: Team | "new" | null; onClose: () => void }) {
  const branches = useBranchOptions();
  const territories = useTerritories();
  const isNew = value === "new";
  const [form, setForm] = useState({ branchId: "", territoryId: "", code: "", name: "" });
  useEffect(() => {
    if (value === "new") setForm({ branchId: branches.data?.items[0]?.id ?? "", territoryId: "", code: "", name: "" });
    else if (value) setForm({ branchId: value.branchId, territoryId: value.territoryId ?? "", code: value.code, name: value.name });
  }, [value, branches.data]);
  const save = useAction({
    run: async () => {
      if (isNew) await orgApi.createTeam({ branchId: form.branchId, territoryId: form.territoryId || null, code: form.code, name: form.name });
      else await orgApi.updateTeam((value as Team).id, { name: form.name, territoryId: form.territoryId || null });
    },
    success: () => [isNew ? "أُنشئ الفريق" : "حُفظ الفريق", isNew ? "كلّف مشرفه ووزّع مناديبه من شاشة توزيع الفرق." : undefined],
    failure: "تعذر الحفظ",
    invalidate: [["org"]],
    onSuccess: () => { onClose(); },
  });
  const branchTerritories = (territories.data?.items ?? []).filter((t) => t.branchId === form.branchId && t.isActive);
  return (
    <FormModal open={!!value} onClose={onClose} title={isNew ? "فريق مبيعات جديد" : `تعديل: ${(value as Team | null)?.name ?? ""}`} submitLabel="حفظ"
      submitting={save.isPending} canSubmit={!(!form.name || (isNew && (!form.code || !form.branchId)))} onSubmit={() => save.mutate()}>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="الفرع" required><SelectInput value={form.branchId} disabled={!isNew} onChange={(e) => setForm({ ...form, branchId: e.target.value, territoryId: "" })} options={(branches.data?.items ?? []).map((b) => ({ value: b.id, label: b.name }))} /></Field>
        <Field label="الرمز" required><TextInput dir="ltr" value={form.code} disabled={!isNew} onChange={(e) => setForm({ ...form, code: e.target.value })} /></Field>
        <Field label="الاسم" required><TextInput value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} autoFocus /></Field>
        <Field label="المنطقة التي يغطيها" hint="اختيارية: بعض الفرق تغطي أكثر من منطقة">
          <SelectInput value={form.territoryId} onChange={(e) => setForm({ ...form, territoryId: e.target.value })} placeholder="—" options={branchTerritories.map((t) => ({ value: t.id, label: t.name }))} />
        </Field>
      </div>
    </FormModal>
  );
}
