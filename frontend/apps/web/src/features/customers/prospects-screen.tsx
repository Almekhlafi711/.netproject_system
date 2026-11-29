import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { Check, CheckCircle2, Clock, Crosshair, MapPin, Phone, Plus, Sparkles, Target, UserRound, X, XCircle } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { LazyMap } from "../../components/map/lazy-map";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { formatDateTime } from "../archive/archive-api";
import { catalogApi, money } from "../catalog/catalog-api";
import { initials } from "../messages/messages-api";
import { useOpenCustomer } from "./customers-screen";
import { customersApi, segmentOf, segments, type Prospect, type ProspectStatus, type Segment } from "./customers-api";

/**
 * العملاء المستهدفون (FR-03): المندوب يرفع من الميدان، والمشرف أو المدير يراجع.
 * BR-02 ظاهر في الواجهة: من رفع الطلب لا يرى زري الاعتماد والرفض على طلبه (والخادم يمنعه أصلاً).
 */
export function ProspectsScreen() {
  const { user } = useAuth();
  const openCustomer = useOpenCustomer();
  const canSubmit = can(user, Permissions.customers.prospectSubmit);
  const [status, setStatus] = useState<ProspectStatus>("Pending");
  const [submitting, setSubmitting] = useState(false);
  const [approving, setApproving] = useState<Prospect | null>(null);
  const [rejecting, setRejecting] = useState<Prospect | null>(null);

  useShortcut(Shortcuts.new, () => setSubmitting(true), { enabled: canSubmit });

  const counts = useQuery({ queryKey: ["crm", "prospects", "counts"], queryFn: customersApi.prospectCounts });
  const list = useQuery({ queryKey: ["crm", "prospects", status], queryFn: () => customersApi.prospects(status) });

  return (
    <section className="space-y-5">
      <PageHeader title="العملاء المستهدفون" breadcrumb={["العملاء", "المستهدفون"]} icon={<Target className="size-5" />}
        subtitle="عملاء محتملون يرفعهم المناديب من الميدان، فيراجعهم شخص آخر ويحوّلهم لعملاء نشطين"
        actions={canSubmit && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setSubmitting(true)} title="F2">رفع عميل مستهدف</Button>} />

      <Tabs active={status} onChange={setStatus} tabs={[
        { key: "Pending", label: "بانتظار المراجعة", count: counts.data?.pending, icon: <Clock className="size-4" /> },
        { key: "Approved", label: "تحوّلوا لعملاء", count: counts.data?.approved, icon: <CheckCircle2 className="size-4" /> },
        { key: "Rejected", label: "مرفوضون", count: counts.data?.rejected, icon: <XCircle className="size-4" /> },
      ]} />

      {list.isPending && <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-64 !rounded-xl" />)}</div>}
      {list.data?.items.length === 0 && (
        <Card><EmptyState icon={<Sparkles className="size-6" />} title={status === "Pending" ? "لا طلبات بانتظار المراجعة" : "لا سجلات"}
          description={status === "Pending" ? "عندما يرفع مندوب عميلاً محتملاً سيظهر هنا." : undefined} /></Card>
      )}

      <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
        {list.data?.items.map((p, k) => {
          const seg = segmentOf(p.segment);
          return (
            <article key={p.id} className="stagger lift flex flex-col overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line" style={stagger(k)}>
              {p.latitude != null && p.longitude != null
                ? <LazyMap height={140} zoom={15} points={[{ id: p.id, lat: p.latitude, lng: p.longitude, color: seg.color, title: p.name }]} />
                : <div className="grid h-[140px] place-items-center bg-surface-alt text-faint"><MapPin className="size-6" /></div>}
              <div className="flex flex-1 flex-col gap-3 p-4">
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <h3 className="font-bold">{p.name}</h3>
                    <p className="text-xs text-muted">{seg.label}{p.territoryName ? ` · ${p.territoryName}` : ""}</p>
                  </div>
                  <span className="rounded-full px-2 py-0.5 text-[11px] font-bold text-white" style={{ background: seg.color }}>{seg.label}</span>
                </div>
                {p.estimatedMonthlyPurchases != null && (
                  <p className="rounded-lg bg-surface-alt px-3 py-2 text-sm">مشتريات شهرية متوقعة: <b className="tabular-nums">{money(p.estimatedMonthlyPurchases)}</b> ر.ي</p>
                )}
                {p.notes && <p className="text-sm text-muted">«{p.notes}»</p>}
                {p.phone && <p className="flex items-center gap-1.5 text-xs text-muted" dir="ltr"><Phone className="size-3.5" />{p.phone}</p>}
                <div className="mt-auto flex items-center gap-2 border-t border-line pt-3 text-xs text-muted">
                  <span className="grid size-6 place-items-center rounded-full bg-primary-soft text-[10px] font-bold text-primary">{initials(p.submittedByName)}</span>
                  رفعه {p.submittedByName} · {formatDateTime(p.submittedAtUtc)}
                </div>
                {p.status !== "Pending" && (
                  <p className={`rounded-lg px-3 py-2 text-xs ${p.status === "Approved" ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
                    {p.status === "Approved" ? "اعتمده" : "رفضه"} {p.reviewedByName}{p.reviewNote ? `: «${p.reviewNote}»` : ""}
                  </p>
                )}
                {p.status === "Pending" && p.canReview && (
                  <div className="flex gap-2">
                    <Button variant="primary" size="sm" className="flex-1" icon={<Check className="size-3.5" />} onClick={() => setApproving(p)}>اعتماد وتحويل لعميل</Button>
                    <Button variant="danger" size="sm" icon={<X className="size-3.5" />} onClick={() => setRejecting(p)}>رفض</Button>
                  </div>
                )}
                {p.status === "Pending" && !p.canReview && p.submittedById === user?.id && (
                  <Badge tone="amber">بانتظار مراجعة مشرف أو مدير (لا تراجع طلبك بنفسك)</Badge>
                )}
                {p.customerId && <Button size="sm" icon={<UserRound className="size-3.5" />} onClick={() => openCustomer({ id: p.customerId!, name: p.name })}>فتح ملف العميل</Button>}
              </div>
            </article>
          );
        })}
      </div>

      <SubmitProspectModal open={submitting} onClose={() => setSubmitting(false)} />
      <ApproveModal prospect={approving} onClose={() => setApproving(null)} onApproved={(id, name) => openCustomer({ id, name })} />
      <RejectModal prospect={rejecting} onClose={() => setRejecting(null)} />
    </section>
  );
}

const emptyProspect = { name: "", segment: "Retail" as Segment, contactPerson: "", phone: "", address: "", latitude: null as number | null, longitude: null as number | null, estimate: "", notes: "" };

function SubmitProspectModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [form, setForm] = useState(emptyProspect);
  useEffect(() => {
    if (open) setForm(emptyProspect);
  }, [open]);

  const save = useAction({
    run: () => customersApi.submitProspect({
      name: form.name, segment: form.segment, contactPerson: form.contactPerson || null, phone: form.phone || null, city: "صنعاء",
      address: form.address || null, latitude: form.latitude, longitude: form.longitude,
      estimatedMonthlyPurchases: form.estimate ? Number(form.estimate) : null, notes: form.notes || null,
    }),
    success: () => ["رُفع العميل المستهدف", "سيراجعه مشرفك أو مدير المبيعات."],
    failure: "تعذر الإرسال",
    invalidate: [["crm", "prospects"]],
    onSuccess: () => { onClose(); },
  });

  const locate = () => navigator.geolocation?.getCurrentPosition(
    (pos) => setForm((f) => ({ ...f, latitude: Math.round(pos.coords.latitude * 1e6) / 1e6, longitude: Math.round(pos.coords.longitude * 1e6) / 1e6 })),
    () => toast.warning("تعذر تحديد موقعك", "انقر على الخريطة بدلاً من ذلك."),
  );

  return (
    <FormModal open={open} onClose={onClose} size="lg" title="رفع عميل مستهدف"
      submitLabel="إرسال للمراجعة" submitting={save.isPending} canSubmit={!!form.name.trim()} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="اسم المحل / العميل" required><TextInput value={form.name} onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))} /></Field>
          <Field label="الشريحة">
            <SelectInput value={form.segment} onChange={(e) => setForm((f) => ({ ...f, segment: e.target.value as Segment }))} options={segments.map((s) => ({ value: s.value, label: s.label }))} />
          </Field>
          <Field label="الشخص المسؤول"><TextInput value={form.contactPerson} onChange={(e) => setForm((f) => ({ ...f, contactPerson: e.target.value }))} /></Field>
          <Field label="الهاتف"><TextInput dir="ltr" value={form.phone} onChange={(e) => setForm((f) => ({ ...f, phone: e.target.value }))} /></Field>
          <Field label="المشتريات الشهرية المتوقعة (ريال)" hint="تقديرك يساعد المراجع على تحديد الحد الائتماني">
            <TextInput dir="ltr" type="number" min={0} value={form.estimate} onChange={(e) => setForm((f) => ({ ...f, estimate: e.target.value }))} />
          </Field>
          <Field label="العنوان"><TextInput value={form.address} onChange={(e) => setForm((f) => ({ ...f, address: e.target.value }))} /></Field>
        </div>
        <div className="flex items-center justify-between">
          <p className="text-sm font-medium">الموقع</p>
          <Button size="sm" icon={<Crosshair className="size-3.5" />} onClick={locate}>موقعي الحالي</Button>
        </div>
        <LazyMap height={200} onPick={(lat, lng) => setForm((f) => ({ ...f, latitude: Math.round(lat * 1e6) / 1e6, longitude: Math.round(lng * 1e6) / 1e6 }))}
          points={form.latitude != null && form.longitude != null ? [{ id: "p", lat: form.latitude, lng: form.longitude, color: segmentOf(form.segment).color, title: form.name || "الموقع" }] : []} />
        <Field label="ملاحظات"><TextArea value={form.notes} onChange={(e) => setForm((f) => ({ ...f, notes: e.target.value }))} placeholder="مثل: يتعامل حالياً مع منافس، يحتاج زيارة أسبوعية…" /></Field>
      </div>
    </FormModal>
  );
}

function ApproveModal({ prospect, onClose, onApproved }: { prospect: Prospect | null; onClose: () => void; onApproved: (id: string, name: string) => void }) {
  const [form, setForm] = useState({ creditLimit: 0, paymentTermDays: 7, priceListId: "", assign: true, note: "" });
  const lists = useQuery({ queryKey: ["catalog", "price-lists"], queryFn: catalogApi.priceLists, enabled: !!prospect });

  useEffect(() => {
    // اقتراح حد ائتماني مبدئي = نصف المشتريات الشهرية المتوقعة
    if (prospect) setForm({ creditLimit: Math.round((prospect.estimatedMonthlyPurchases ?? 0) / 2), paymentTermDays: 7, priceListId: "", assign: true, note: "" });
  }, [prospect]);

  const save = useAction({
    run: () => customersApi.approveProspect(prospect!.id, {
      creditLimit: Number(form.creditLimit), paymentTermDays: Number(form.paymentTermDays), priceListId: form.priceListId || null,
      assignToSubmitter: form.assign, note: form.note || null,
    }),
    success: () => ["تحوّل إلى عميل نشط 🎉", "فُتح ملفه برمز متسلسل."],
    failure: "تعذر الاعتماد",
    invalidate: [["crm"]],
    onSuccess: (customerId) => {
      onApproved(customerId, prospect!.name);
      onClose();
    },
  });

  return (
    <FormModal open={!!prospect} onClose={onClose} title={`اعتماد ${prospect?.name ?? ""}`} submitLabel="اعتماد وفتح ملف العميل"
      submitting={save.isPending} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="الحد الائتماني (ريال)" hint="مقترح: نصف المشتريات المتوقعة"><TextInput dir="ltr" type="number" min={0} value={form.creditLimit} onChange={(e) => setForm((f) => ({ ...f, creditLimit: Number(e.target.value) }))} /></Field>
          <Field label="أجل السداد (يوم)"><TextInput dir="ltr" type="number" min={0} max={365} value={form.paymentTermDays} onChange={(e) => setForm((f) => ({ ...f, paymentTermDays: Number(e.target.value) }))} /></Field>
        </div>
        <Field label="قائمة الأسعار">
          <SelectInput value={form.priceListId} onChange={(e) => setForm((f) => ({ ...f, priceListId: e.target.value }))} placeholder="القائمة الافتراضية"
            options={(lists.data ?? []).filter((l) => l.isActive).map((l) => ({ value: l.id, label: l.name }))} />
        </Field>
        <label className="flex items-center gap-2 rounded-xl bg-surface-alt p-3 text-sm">
          <input type="checkbox" checked={form.assign} onChange={(e) => setForm((f) => ({ ...f, assign: e.target.checked }))} className="size-4 accent-[var(--sr-primary)]" />
          إسناده لمن استقطبه ({prospect?.submittedByName})
        </label>
        <Field label="ملاحظة المراجعة"><TextInput value={form.note} onChange={(e) => setForm((f) => ({ ...f, note: e.target.value }))} /></Field>
      </div>
    </FormModal>
  );
}

function RejectModal({ prospect, onClose }: { prospect: Prospect | null; onClose: () => void }) {
  const [reason, setReason] = useState("");
  const save = useAction({
    run: () => customersApi.rejectProspect(prospect!.id, reason),
    success: () => ["رُفض الطلب", "يرى المندوب السبب في قائمته."],
    failure: "تعذر الرفض",
    invalidate: [["crm", "prospects"]],
    onSuccess: () => {
      setReason("");
      onClose();
    },
  });

  return (
    <FormModal open={!!prospect} onClose={onClose} title={`رفض ${prospect?.name ?? ""}`} submitLabel="رفض"
      submitting={save.isPending} canSubmit={!!reason.trim()} onSubmit={() => save.mutate()} danger>
      <Field label="سبب الرفض" required><TextArea value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: خارج مناطق التغطية، مكرر مع عميل قائم…" /></Field>
    </FormModal>
  );
}
