import { useEffect, useState } from "react";
import { Map as MapIcon, Pencil, Plus, Power } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAction } from "../../lib/use-action";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { PageHeader, StatusPill } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { confirmAction } from "../../components/ui/confirm";
import { orgApi, type Territory } from "./org-api";
import { useBranchOptions, useTeams, useTerritories } from "./org-queries";

// المناطق البيعية (FR-01): إنشاء وتعديل وإيقاف داخل الفرع لمن يملك `org.structure.manage`، ولغيره قراءة. وكل منطقة بالفرق
// النشطة التي تغطيها.

export function TerritoriesScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.organization.manage);
  const territories = useTerritories();
  const teams = useTeams();
  const [editing, setEditing] = useState<Territory | "new" | null>(null);
  const deactivate = useAction({
    run: (t: Territory) => orgApi.deactivateTerritory(t.id),
    success: "أُوقفت المنطقة",
    failure: "تعذر الإيقاف",
    invalidate: [["org"]],
  });

  const list = territories.data?.items ?? [];
  return (
    <section className="space-y-5">
      <PageHeader title="المناطق البيعية" breadcrumb={["الهيكل التنظيمي", "المناطق البيعية"]} icon={<MapIcon className="size-5" />}
        subtitle="المناطق التي تغطيها الفروع؛ يُنسب إليها العملاء والفرق، وتُحلَّل عليها المبيعات وصافي الربح."
        actions={canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setEditing("new")}>منطقة جديدة</Button>} />

      {territories.isPending ? <Skeleton className="h-40 !rounded-xl" /> : list.length === 0 ? (
        <EmptyState icon={<MapIcon className="size-6" />} title="لا مناطق بعد" />
      ) : (
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
          {list.map((t, i) => {
            const covering = (teams.data?.items ?? []).filter((x) => x.territoryId === t.id && x.isActive);
            return (
              <Card key={t.id} className="stagger" style={stagger(i)}>
                <div className="flex items-start justify-between gap-3">
                  <div>
                    <p className="flex items-center gap-2 text-lg font-bold">{t.name}<span className="font-mono text-xs text-faint">{t.code}</span></p>
                    <p className="text-sm text-muted">{t.branchName}</p>
                  </div>
                  <StatusPill active={t.isActive} inactiveText="موقوفة" />
                </div>
                {t.description && <p className="mt-2 text-sm text-muted">{t.description}</p>}
                <div className="mt-3 flex flex-wrap gap-1.5">
                  {covering.length === 0 ? <Badge tone="amber">لا يغطيها فريق</Badge> : covering.map((x) => <Badge key={x.id} tone="blue">{x.name}</Badge>)}
                </div>
                {canManage && t.isActive && (
                  <div className="mt-4 flex gap-2 border-t border-line pt-3">
                    <Button size="sm" icon={<Pencil className="size-3.5" />} onClick={() => setEditing(t)}>تعديل</Button>
                    <Button size="sm" variant="danger" icon={<Power className="size-3.5" />}
                      onClick={async () => (await confirmAction({ title: `إيقاف منطقة «${t.name}»`, confirmLabel: "إيقاف", danger: true })) && deactivate.mutate(t)}>إيقاف</Button>
                  </div>
                )}
              </Card>
            );
          })}
        </div>
      )}
      <TerritoryModal value={editing} onClose={() => setEditing(null)} />
    </section>
  );
}

function TerritoryModal({ value, onClose }: { value: Territory | "new" | null; onClose: () => void }) {
  const branches = useBranchOptions();
  const isNew = value === "new";
  const [form, setForm] = useState({ branchId: "", code: "", name: "", description: "" });
  useEffect(() => {
    if (value === "new") setForm({ branchId: branches.data?.items[0]?.id ?? "", code: "", name: "", description: "" });
    else if (value) setForm({ branchId: value.branchId, code: value.code, name: value.name, description: value.description ?? "" });
  }, [value, branches.data]);
  const save = useAction({
    run: async () => {
      if (isNew) await orgApi.createTerritory({ branchId: form.branchId, code: form.code, name: form.name, description: form.description || null });
      else await orgApi.updateTerritory((value as Territory).id, { name: form.name, description: form.description || null });
    },
    success: () => isNew ? "أُنشئت المنطقة" : "حُفظت المنطقة",
    failure: "تعذر الحفظ",
    invalidate: [["org"]],
    onSuccess: () => { onClose(); },
  });
  return (
    <FormModal open={!!value} onClose={onClose} title={isNew ? "منطقة بيعية جديدة" : `تعديل: ${(value as Territory | null)?.name ?? ""}`} submitLabel="حفظ"
      submitting={save.isPending} canSubmit={!(!form.name || (isNew && (!form.code || !form.branchId)))} onSubmit={() => save.mutate()}>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="الفرع" required><SelectInput value={form.branchId} disabled={!isNew} onChange={(e) => setForm({ ...form, branchId: e.target.value })} options={(branches.data?.items ?? []).map((b) => ({ value: b.id, label: b.name }))} /></Field>
        <Field label="الرمز" required hint="لاتيني وأرقام وشرطة"><TextInput dir="ltr" value={form.code} disabled={!isNew} onChange={(e) => setForm({ ...form, code: e.target.value })} /></Field>
        <div className="sm:col-span-2"><Field label="الاسم" required><TextInput value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} autoFocus /></Field></div>
        <div className="sm:col-span-2"><Field label="الوصف"><TextArea rows={2} value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></Field></div>
      </div>
    </FormModal>
  );
}
