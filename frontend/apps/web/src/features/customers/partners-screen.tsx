import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Handshake, MapPin, Pencil, Phone, Plus, Power, Trash2, Truck, UserCheck } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { money, todayIso } from "../catalog/catalog-api";
import { formatDate } from "../archive/archive-api";
import { customersApi, termsLabel, type Partner, type PartnerInput, type PartnerKind } from "./customers-api";

const kindLabels: Record<PartnerKind, string> = { Distributor: "موزع", Agent: "وكيل" };

/**
 * الموزعون والوكلاء (FR-05): شروط كل شريك التجارية وعقده وشرائح حوافزه.
 * كل شريك «مركز ربحية» مستقل يُحتسب صافي ربحه لاحقاً (FR-26، الدورة S8).
 */
export function PartnersScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.customers.partnersManage);
  const [kind, setKind] = useState<PartnerKind | "">("");
  const [editing, setEditing] = useState<Partner | "new" | null>(null);

  const partners = useQuery({ queryKey: ["crm", "partners", kind], queryFn: () => customersApi.partners(kind) });
  const all = useQuery({ queryKey: ["crm", "partners", ""], queryFn: () => customersApi.partners("") });

  const toggle = useAction({
    run: (p: Partner) => customersApi.setPartnerActive(p.id, !p.isActive),
    failure: "تعذر التنفيذ",
    invalidate: [["crm", "partners"]],
  });

  const list = all.data ?? [];
  return (
    <section className="space-y-5">
      <PageHeader title="الموزعون والوكلاء" breadcrumb={["العملاء", "الموزعون والوكلاء"]} icon={<Handshake className="size-5" />}
        subtitle="الشروط التجارية: الخصم التجاري، شرائح الحوافز الكمية، وآجال السداد"
        actions={canManage && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setEditing("new")}>شريك جديد</Button>} />

      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="موزعون" value={list.filter((p) => p.kind === "Distributor").length} icon={<Truck className="size-5" />} tone="info" />
        <StatCard className="stagger" style={stagger(1)} label="وكلاء" value={list.filter((p) => p.kind === "Agent").length} icon={<UserCheck className="size-5" />} />
        <StatCard className="stagger" style={stagger(2)} label="عقود تنتهي خلال 30 يوماً" value={list.filter((p) => p.contractState === "Expiring").length} icon={<AlertTriangle className="size-5" />} tone="warning" />
        <StatCard className="stagger" style={stagger(3)} label="إجمالي حدود الائتمان" value={money(list.reduce((s, p) => s + p.creditLimit, 0))} hint="ريال يمني" icon={<Handshake className="size-5" />} tone="success" />
      </div>

      <Tabs active={kind} onChange={setKind} tabs={[
        { key: "", label: "الكل", count: list.length },
        { key: "Distributor", label: "الموزعون", count: list.filter((p) => p.kind === "Distributor").length },
        { key: "Agent", label: "الوكلاء", count: list.filter((p) => p.kind === "Agent").length },
      ]} />

      {partners.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">{[0, 1].map((k) => <Skeleton key={k} className="h-72 !rounded-xl" />)}</div>}
      {partners.data?.length === 0 && <Card><EmptyState icon={<Handshake className="size-6" />} title="لا شركاء بعد" /></Card>}

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {partners.data?.map((p, k) => <PartnerCard key={p.id} p={p} index={k} canManage={canManage} onEdit={() => setEditing(p)} onToggle={() => toggle.mutate(p)} />)}
      </div>

      <PartnerModal editing={editing} onClose={() => setEditing(null)} />
    </section>
  );
}

function PartnerCard({ p, index, canManage, onEdit, onToggle }: { p: Partner; index: number; canManage: boolean; onEdit: () => void; onToggle: () => void }) {
  const maxTier = Math.max(...p.tiers.map((t) => t.bonusPercent), 1);
  return (
    <article className={`stagger lift overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line ${p.isActive ? "" : "opacity-60"}`} style={stagger(index)}>
      <div className="flex items-start justify-between gap-3 p-5">
        <div className="flex items-center gap-3">
          <span className={`grid size-12 place-items-center rounded-xl ${p.kind === "Distributor" ? "bg-info-soft text-info" : "bg-[var(--sr-section-crm)]/10 text-[var(--sr-section-crm)]"}`}>
            {p.kind === "Distributor" ? <Truck className="size-6" /> : <UserCheck className="size-6" />}
          </span>
          <div>
            <h3 className="text-lg font-bold">{p.name}</h3>
            <p className="flex flex-wrap items-center gap-x-3 text-xs text-muted">
              <span dir="ltr" className="whitespace-nowrap font-mono">{p.code}</span>
              <span>{kindLabels[p.kind]}</span>
              {p.territoryName && <span className="flex items-center gap-1"><MapPin className="size-3" />{p.territoryName}</span>}
              {p.phone && <span dir="ltr" className="flex items-center gap-1"><Phone className="size-3" />{p.phone}</span>}
            </p>
          </div>
        </div>
        {p.contractState === "Expiring" && <Badge tone="amber" dot>ينتهي خلال {p.daysToExpiry} يوماً</Badge>}
        {p.contractState === "Expired" && <Badge tone="red" dot>العقد منتهٍ</Badge>}
        {p.contractState === "Active" && <Badge tone="green" dot>{p.isActive ? "ساري" : "موقوف"}</Badge>}
      </div>

      <dl className="grid grid-cols-3 border-y border-line text-center">
        {[["الخصم التجاري", `${p.tradeDiscountPercent}%`], ["السداد", termsLabel(p.paymentTermDays)], ["الحد الائتماني", money(p.creditLimit)]].map(([k, v]) => (
          <div key={k} className="border-e border-line px-2 py-3 last:border-e-0">
            <dt className="text-[11px] text-muted">{k}</dt>
            <dd className="mt-0.5 font-bold tabular-nums">{v}</dd>
          </div>
        ))}
      </dl>

      <div className="space-y-2 p-5">
        <p className="text-xs font-semibold text-muted">شرائح الحوافز الكمية (كراتين شهرياً)</p>
        {p.tiers.length === 0 && <p className="text-xs text-faint">لا شرائح</p>}
        {/* درجات تصاعدية: طول كل درجة يعكس نسبة الحافز */}
        <div className="flex items-end gap-2">
          {p.tiers.map((t, k) => (
            <div key={k} className="flex flex-1 flex-col items-center gap-1">
              <span className="text-xs font-bold text-success">{t.bonusPercent}%</span>
              <span className="w-full rounded-t-lg bg-gradient-to-t from-success/70 to-success/30" style={{ height: `${16 + (t.bonusPercent / maxTier) * 44}px` }} />
              <span className="text-[11px] tabular-nums text-muted">≥ {t.minQuantity.toLocaleString("en-US")}</span>
            </div>
          ))}
        </div>
        <p className="pt-2 text-xs text-faint">العقد من {formatDate(p.contractStart)} {p.contractEnd ? `حتى ${formatDate(p.contractEnd)}` : "(مفتوح)"}</p>
        {p.notes && <p className="rounded-lg bg-surface-alt px-3 py-2 text-xs text-muted">{p.notes}</p>}
        {canManage && (
          <div className="flex gap-2 pt-1">
            <Button size="sm" icon={<Pencil className="size-3.5" />} onClick={onEdit}>تعديل الشروط</Button>
            <Button size="sm" variant="ghost" icon={<Power className="size-3.5" />} onClick={onToggle}>{p.isActive ? "إيقاف" : "تفعيل"}</Button>
          </div>
        )}
      </div>
    </article>
  );
}

const blank: PartnerInput = {
  name: "", kind: "Distributor", tradeDiscountPercent: 10, paymentTermDays: 30, creditLimit: 0, contractStart: todayIso(), contractEnd: null, tiers: [{ minQuantity: 500, bonusPercent: 1 }],
};

function PartnerModal({ editing, onClose }: { editing: Partner | "new" | null; onClose: () => void }) {
  const [form, setForm] = useState<PartnerInput>(blank);

  useEffect(() => {
    if (editing === "new") setForm(blank);
    else if (editing) {
      setForm({
        name: editing.name, kind: editing.kind, territoryId: editing.territoryId, contactPerson: editing.contactPerson, phone: editing.phone,
        city: editing.city, address: editing.address, tradeDiscountPercent: editing.tradeDiscountPercent, paymentTermDays: editing.paymentTermDays,
        creditLimit: editing.creditLimit, contractStart: editing.contractStart, contractEnd: editing.contractEnd, notes: editing.notes, tiers: editing.tiers,
      });
    }
  }, [editing]);

  const save = useAction({
    run: () => (editing === "new" ? customersApi.createPartner(form).then(() => undefined) : customersApi.updatePartner((editing as Partner).id, form)),
    success: "حُفظت بيانات الشريك",
    failure: "تعذر الحفظ",
    invalidate: [["crm", "partners"]],
    onSuccess: () => { onClose(); },
  });

  const set = <K extends keyof PartnerInput>(k: K, v: PartnerInput[K]) => setForm((f) => ({ ...f, [k]: v }));
  const setTier = (i: number, key: "minQuantity" | "bonusPercent", v: number) =>
    setForm((f) => ({ ...f, tiers: f.tiers.map((t, k) => (k === i ? { ...t, [key]: v } : t)) }));

  return (
    <FormModal open={!!editing} onClose={onClose} size="lg" title={editing === "new" ? "شريك جديد" : `تعديل ${(editing as Partner | null)?.name ?? ""}`}
      submitLabel="حفظ" submitting={save.isPending} canSubmit={!!form.name.trim()} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-5">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="الاسم" required><TextInput value={form.name} onChange={(e) => set("name", e.target.value)} /></Field>
          <Field label="النوع">
            <SelectInput value={form.kind} onChange={(e) => set("kind", e.target.value as PartnerKind)} options={[{ value: "Distributor", label: "موزع (يشتري ويعيد البيع)" }, { value: "Agent", label: "وكيل (يبيع بعمولة)" }]} />
          </Field>
          <Field label="الشخص المسؤول"><TextInput value={form.contactPerson ?? ""} onChange={(e) => set("contactPerson", e.target.value)} /></Field>
          <Field label="الهاتف"><TextInput dir="ltr" value={form.phone ?? ""} onChange={(e) => set("phone", e.target.value)} /></Field>
          <Field label="الخصم التجاري %"><TextInput dir="ltr" type="number" min={0} max={40} step="0.5" value={form.tradeDiscountPercent} onChange={(e) => set("tradeDiscountPercent", Number(e.target.value))} /></Field>
          <Field label="أجل السداد (يوم)"><TextInput dir="ltr" type="number" min={0} max={365} value={form.paymentTermDays} onChange={(e) => set("paymentTermDays", Number(e.target.value))} /></Field>
          <Field label="الحد الائتماني (ريال)"><TextInput dir="ltr" type="number" min={0} value={form.creditLimit} onChange={(e) => set("creditLimit", Number(e.target.value))} /></Field>
          <Field label="المدينة"><TextInput value={form.city ?? ""} onChange={(e) => set("city", e.target.value)} /></Field>
          <Field label="بداية العقد"><TextInput type="date" dir="ltr" value={form.contractStart} onChange={(e) => set("contractStart", e.target.value)} /></Field>
          <Field label="نهاية العقد" hint="فارغ = مفتوح"><TextInput type="date" dir="ltr" value={form.contractEnd ?? ""} onChange={(e) => set("contractEnd", e.target.value || null)} /></Field>
        </div>

        <div className="space-y-2">
          <div className="flex items-center justify-between">
            <p className="text-sm font-bold">شرائح الحوافز الكمية</p>
            <Button size="sm" icon={<Plus className="size-3.5" />} disabled={form.tiers.length >= 10}
              onClick={() => set("tiers", [...form.tiers, { minQuantity: (form.tiers.at(-1)?.minQuantity ?? 0) + 500, bonusPercent: (form.tiers.at(-1)?.bonusPercent ?? 0) + 1 }])}>شريحة</Button>
          </div>
          {form.tiers.map((t, i) => (
            <div key={i} className="animate-in flex items-end gap-2">
              <Field label={i === 0 ? "من كمية (كرتون/شهر)" : ""}><TextInput dir="ltr" type="number" min={1} value={t.minQuantity} onChange={(e) => setTier(i, "minQuantity", Number(e.target.value))} /></Field>
              <Field label={i === 0 ? "حافز %" : ""}><TextInput dir="ltr" type="number" min={0.5} max={30} step="0.5" value={t.bonusPercent} onChange={(e) => setTier(i, "bonusPercent", Number(e.target.value))} /></Field>
              <Button variant="ghost" size="sm" aria-label="حذف الشريحة" icon={<Trash2 className="size-4" />} onClick={() => set("tiers", form.tiers.filter((_, k) => k !== i))} />
            </div>
          ))}
        </div>
        <Field label="ملاحظات"><TextArea value={form.notes ?? ""} onChange={(e) => set("notes", e.target.value)} /></Field>
      </div>
    </FormModal>
  );
}
