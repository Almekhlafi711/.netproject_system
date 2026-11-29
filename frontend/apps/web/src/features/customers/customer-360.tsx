import { useEffect, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowLeftRight, Ban, CalendarClock, CircleDollarSign, ClipboardList, FileText, History, HandCoins, MapPin, Navigation, Pencil,
  Phone, PlayCircle, Receipt, ScrollText, ShieldCheck, Tag, Undo2, UserRound,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { api } from "../../lib/api";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Tabs } from "../../components/ui/overlay";
import { Skeleton, stagger } from "../../components/ui/motion";
import { LazyMap } from "../../components/map/lazy-map";
import { initials } from "../messages/messages-api";
import { catalogApi, money } from "../catalog/catalog-api";
import { formatDate, formatDateTime } from "../archive/archive-api";
import { fieldApi, minutesText, outcomeInfo } from "../field/field-api";
import { CustomerFormModal } from "./customer-form";
import { TransferModal } from "./transfer-modal";
import { customersApi, debtLabels, segmentOf, termsLabel, type CustomerDetail } from "./customers-api";
import { CustomerAccountTab, InvoicesTable } from "../sales/sales-screens";

type TabKey = "overview" | "assignments" | "sales" | "collections" | "visits" | "audit";

/**
 * ملف العميل 360° (فكرة النموذج الأولي): كل ما يخص العميل في شاشة واحدة بتبويبات.
 * يُفتح في تبويب مستقل لكل عميل، فيمكن مقارنة عميلين في تبويبين متجاورين.
 * المبيعات والتحصيل والزيارات تُملأ تلقائياً مع دورتي التتبع (S3) والمبيعات (S5).
 */
export function Customer360Screen({ params }: { params?: Record<string, string> }) {
  const id = params?.id ?? "";
  const { user } = useAuth();
  const [tab, setTab] = useState<TabKey>("overview");
  const [dialog, setDialog] = useState<"edit" | "credit" | "transfer" | "suspend" | null>(null);

  const detail = useQuery({ queryKey: ["crm", "customer", id], queryFn: () => customersApi.detail(id), enabled: !!id });
  const c = detail.data;

  const canManage = can(user, Permissions.customers.manage);
  const canAssign = can(user, Permissions.customers.assign);
  const canAudit = can(user, Permissions.governance.auditRead);

  const reactivate = useAction({
    run: () => customersApi.setStatus(id, "Active"),
    success: "أُعيد تفعيل العميل",
    failure: "تعذر التنفيذ",
    invalidate: [["crm"]],
  });

  if (detail.isPending) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-40 w-full !rounded-2xl" />
        <div className="grid grid-cols-1 gap-4 md:grid-cols-4">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-24 !rounded-xl" />)}</div>
        <Skeleton className="h-80 w-full !rounded-xl" />
      </div>
    );
  }

  if (!c) return <EmptyState icon={<UserRound className="size-6" />} title="العميل غير موجود أو خارج نطاقك" description={detail.error ? errorMessage(detail.error) : undefined} />;

  const seg = segmentOf(c.segment);
  const tabs: { key: TabKey; label: string; count?: number; icon?: React.ReactNode }[] = [
    { key: "overview", label: "نظرة عامة", icon: <ClipboardList className="size-4" /> },
    { key: "assignments", label: "سجل الإسناد", count: c.assignments.length, icon: <History className="size-4" /> },
    { key: "sales", label: "المبيعات", icon: <Receipt className="size-4" /> },
    { key: "collections", label: "الحساب والذمم", icon: <HandCoins className="size-4" /> },
    { key: "visits", label: "الزيارات", icon: <Navigation className="size-4" /> },
    ...(canAudit ? [{ key: "audit" as const, label: "سجل التدقيق", icon: <ScrollText className="size-4" /> }] : []),
  ];

  return (
    <section className="space-y-5">
      {/* ===== رأس الملف ===== */}
      <div className="animate-in relative overflow-hidden rounded-2xl bg-surface p-5 shadow-card ring-1 ring-line">
        <div className="absolute inset-y-0 start-0 w-1.5" style={{ background: seg.color }} />
        <div className="absolute -end-16 -top-16 size-56 rounded-full opacity-10 blur-2xl" style={{ background: seg.color }} />
        <div className="relative flex flex-wrap items-start justify-between gap-4">
          <div className="flex items-center gap-4">
            <span className="grid size-16 place-items-center rounded-2xl text-xl font-black text-white shadow-card" style={{ background: seg.color }}>{initials(c.name)}</span>
            <div>
              <div className="flex flex-wrap items-center gap-2">
                <h1 className="text-2xl font-bold">{c.name}</h1>
                {c.status === "Active" ? <Badge tone="green" dot>نشط</Badge> : <Badge tone="red" dot>موقوف</Badge>}
              </div>
              <p className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted">
                <span dir="ltr" className="whitespace-nowrap font-mono">{c.code}</span>
                <span className="flex items-center gap-1"><Tag className="size-3.5" />{seg.label}</span>
                {c.territoryName && <span className="flex items-center gap-1"><MapPin className="size-3.5" />{c.territoryName}</span>}
                {c.phone && <a href={`tel:${c.phone}`} dir="ltr" className="flex items-center gap-1 hover:text-primary"><Phone className="size-3.5" />{c.phone}</a>}
              </p>
              {c.status === "Suspended" && c.statusReason && <p className="mt-2 rounded-lg bg-danger-soft px-3 py-1.5 text-xs font-semibold text-danger">سبب الإيقاف: {c.statusReason}</p>}
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            {canManage && <Button icon={<Pencil className="size-4" />} onClick={() => setDialog("edit")}>تعديل</Button>}
            {canManage && <Button icon={<CircleDollarSign className="size-4" />} onClick={() => setDialog("credit")}>الشروط الائتمانية</Button>}
            {canAssign && <Button variant="primary" icon={<ArrowLeftRight className="size-4" />} onClick={() => setDialog("transfer")}>{c.currentRepId ? "تحويل لمندوب آخر" : "إسناد لمندوب"}</Button>}
            {canManage && (c.status === "Active"
              ? <Button variant="danger" icon={<Ban className="size-4" />} onClick={() => setDialog("suspend")}>إيقاف</Button>
              : <Button icon={<PlayCircle className="size-4" />} loading={reactivate.isPending} onClick={() => reactivate.mutate()}>إعادة التفعيل</Button>)}
          </div>
        </div>
      </div>

      {/* ===== مؤشرات سريعة ===== */}
      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} icon={<CircleDollarSign className="size-5" />} label="الحد الائتماني" value={`${money(c.creditLimit)} ر.ي`} hint="لا بيع آجل يتجاوزه دون اعتماد (BR-06)" />
        <StatCard className="stagger" style={stagger(1)} icon={<CalendarClock className="size-5" />} label="شروط السداد" value={termsLabel(c.paymentTermDays)} hint={c.priceListName ? `قائمة: ${c.priceListName}` : "القائمة الافتراضية"} />
        <StatCard className="stagger" style={stagger(2)} icon={<UserRound className="size-5" />} label="المندوب الحالي" value={c.currentRepName ?? "بلا مندوب"} hint={c.assignments[0] ? `منذ ${formatDate(c.assignments[0].validFrom)}` : "لم يُسند بعد"} />
        <StatCard className="stagger" style={stagger(3)} icon={<ShieldCheck className="size-5" />} label="النطاق الجغرافي" value={c.latitude != null ? `${c.geofenceMeters ?? 150} م` : "بلا موقع"} hint={c.latitude != null ? "حول موقع المحل" : "حدد الموقع من «تعديل»"} />
      </div>

      <Tabs tabs={tabs} active={tab} onChange={setTab} />

      <div key={tab} className="animate-in">
        {tab === "overview" && <Overview c={c} />}
        {tab === "assignments" && <AssignmentTimeline c={c} />}
        {tab === "sales" && <InvoicesTable customerId={c.id} compact />}
        {tab === "collections" && <CustomerAccountTab customerId={c.id} customerName={c.name} />}
        {tab === "visits" && <VisitsTab customerId={c.id} />}
        {tab === "audit" && <AuditTab id={c.id} />}
      </div>

      <CustomerFormModal open={dialog === "edit"} onClose={() => setDialog(null)} editing={c} />
      <CreditModal open={dialog === "credit"} onClose={() => setDialog(null)} c={c} />
      <SuspendModal open={dialog === "suspend"} onClose={() => setDialog(null)} c={c} />
      <TransferModal open={dialog === "transfer"} onClose={() => setDialog(null)} customerIds={[c.id]} currentRepId={c.currentRepId}
        title={c.currentRepId ? `تحويل ${c.name} من ${c.currentRepName}` : `إسناد ${c.name}`} />
    </section>
  );
}

function Overview({ c }: { c: CustomerDetail }) {
  const seg = segmentOf(c.segment);
  const rows: [string, string | null][] = [
    ["الاسم القانوني", c.legalName], ["الشخص المسؤول", c.contactPerson], ["الهاتف", c.phone], ["المدينة", c.city], ["العنوان", c.address],
    ["الفرع", c.branchName], ["المنطقة البيعية", c.territoryName], ["الرقم الضريبي", c.taxNumber], ["السجل التجاري", c.commercialRegister],
    ["تاريخ فتح الملف", formatDate(c.createdAtUtc)], ["آخر تعديل", c.modifiedAtUtc ? formatDateTime(c.modifiedAtUtc) : null],
  ];

  return (
    <div className="grid grid-cols-1 gap-4 xl:grid-cols-5">
      <Card className="xl:col-span-2">
        <h2 className="mb-3 flex items-center gap-2 font-bold"><FileText className="size-4 text-primary" /> البيانات الأساسية</h2>
        <dl className="divide-y divide-line text-sm">
          {rows.map(([k, v]) => (
            <div key={k} className="flex justify-between gap-3 py-2">
              <dt className="text-muted">{k}</dt>
              <dd className="text-end font-medium">{v || <span className="text-faint">—</span>}</dd>
            </div>
          ))}
        </dl>
        {c.sourceProspectId && <p className="mt-3 rounded-lg bg-info-soft px-3 py-2 text-xs text-info">نشأ هذا العميل من «عميل مستهدف» رفعه مندوب واعتمده مراجع (FR-03).</p>}
        {c.notes && <p className="mt-3 rounded-lg bg-surface-alt p-3 text-sm text-muted">{c.notes}</p>}
      </Card>

      <Card className="xl:col-span-3" padded={false}>
        <div className="flex items-center justify-between px-5 pt-4">
          <h2 className="flex items-center gap-2 font-bold"><MapPin className="size-4 text-primary" /> الموقع والنطاق الجغرافي</h2>
          {c.latitude != null && (
            <a target="_blank" rel="noreferrer" className="text-xs font-semibold text-primary hover:underline"
              href={`https://www.openstreetmap.org/?mlat=${c.latitude}&mlon=${c.longitude}#map=17/${c.latitude}/${c.longitude}`}>فتح في خريطة كاملة ↗</a>
          )}
        </div>
        <div className="p-4">
          {c.latitude != null && c.longitude != null ? (
            <LazyMap height={330} points={[{ id: c.id, lat: c.latitude, lng: c.longitude, color: seg.color, title: c.name, subtitle: c.address ?? undefined, radius: c.geofenceMeters ?? 150 }]} />
          ) : (
            <EmptyState icon={<MapPin className="size-6" />} title="لم يُحدد موقع العميل" description="بدون موقع لا يمكن التحقق من وجود المندوب عند الزيارة (BR-11). حدده من «تعديل»." />
          )}
        </div>
      </Card>
    </div>
  );
}

function AssignmentTimeline({ c }: { c: CustomerDetail }) {
  if (c.assignments.length === 0) {
    return <Card><EmptyState icon={<History className="size-6" />} title="لم يُسند العميل لأي مندوب بعد" /></Card>;
  }

  return (
    <Card>
      <p className="mb-4 text-sm text-muted">كل فترة إسناد محفوظة ولا تُحذف (BR-04)، والفواتير تبقى منسوبة لمن أصدرها.</p>
      <ol className="relative space-y-4">
        {c.assignments.map((a, k) => (
          <li key={a.id} className="stagger relative flex gap-4" style={stagger(k)}>
            {k < c.assignments.length - 1 && <span className="absolute start-5 top-11 h-[calc(100%-1rem)] w-px bg-line" aria-hidden />}
            <span className={`z-[1] grid size-10 shrink-0 place-items-center rounded-full text-xs font-bold ring-4 ring-surface ${a.isCurrent ? "bg-primary text-primary-fg" : "bg-surface-alt text-muted"}`}>{initials(a.repName)}</span>
            <div className={`flex-1 rounded-xl p-4 ring-1 ${a.isCurrent ? "bg-primary-soft/60 ring-primary/30" : "ring-line"}`}>
              <div className="flex flex-wrap items-center justify-between gap-2">
                <p className="font-bold">{a.repName} {a.isCurrent && <Badge tone="blue">الحالي</Badge>}</p>
                <p className="text-xs text-muted" dir="ltr">{a.validFrom} → {a.validTo ?? "الآن"}</p>
              </div>
              {a.previousRepName && <p className="mt-1 flex items-center gap-1.5 text-sm text-muted"><Undo2 className="size-3.5" /> محوّل من {a.previousRepName}</p>}
              {a.debtResponsibility && <p className="mt-1 text-xs text-warning">{debtLabels[a.debtResponsibility]}</p>}
              {a.reason && <p className="mt-2 text-sm">«{a.reason}»</p>}
              <p className="mt-2 text-xs text-faint">بواسطة {a.assignedByName} · {formatDateTime(a.assignedAtUtc)}</p>
            </div>
          </li>
        ))}
      </ol>
    </Card>
  );
}

/** زيارات العميل الفعلية من وحدة الميدان، بنتيجة التحقق الجغرافي لكل زيارة (FR-19). */
function VisitsTab({ customerId }: { customerId: string }) {
  const visits = useQuery({ queryKey: ["field", "visits", "customer", customerId], queryFn: () => fieldApi.visits({ page: 1, customerId, pageSize: 50 }) });
  if (visits.isPending) return <Card><Skeleton className="h-40" /></Card>;
  if (!visits.data?.items.length) return <Card><EmptyState icon={<Navigation className="size-6" />} title="لم يُزر هذا العميل بعد" description="تظهر هنا كل زيارة مع وقت الوصول والانصراف والتحقق من وجود المندوب داخل نطاق المحل." /></Card>;
  return (
    <Card padded={false}>
      <ul className="divide-y divide-line">
        {visits.data.items.map((v, k) => (
          <li key={v.id} style={stagger(k)} className="stagger flex flex-wrap items-center gap-3 px-4 py-3">
            <span className={`grid size-9 place-items-center rounded-full ${v.withinGeofence ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>{v.withinGeofence ? <ShieldCheck className="size-4" /> : <MapPin className="size-4" />}</span>
            <div className="min-w-0 flex-1">
              <p className="text-sm font-semibold">{v.repName} <span className="text-xs font-normal text-muted">· {formatDateTime(v.checkInAtUtc)}</span></p>
              <p className="text-xs text-muted">{v.withinGeofence ? `داخل النطاق (${Math.round(v.distanceMeters)} م)` : `خارج النطاق ${Math.round(v.distanceMeters)} م — «${v.exceptionReason}»`}{v.durationMinutes != null && ` · ${minutesText(v.durationMinutes)}`}</p>
            </div>
            {v.outcome && <span className="rounded-full px-2 py-0.5 text-[11px] font-bold text-white" style={{ background: outcomeInfo[v.outcome].color }}>{outcomeInfo[v.outcome].label}</span>}
          </li>
        ))}
      </ul>
    </Card>
  );
}

interface AuditRow { id: string; action: string; userName: string | null; timestampUtc: string; changedColumns: string | null }

function AuditTab({ id }: { id: string }) {
  const audit = useQuery({
    queryKey: ["gov", "audit", "customer", id],
    queryFn: () => api.get<{ items: AuditRow[] }>(`/api/v1/gov/audit-logs?entityId=${id}&pageSize=50`),
  });
  const actions: Record<string, string> = { Insert: "إنشاء", Update: "تعديل", Delete: "حذف" };

  return (
    <Card padded={false}>
      <ul className="divide-y divide-line">
        {audit.isPending && <li className="p-4"><Skeleton className="h-4 w-1/2" /></li>}
        {audit.data?.items.length === 0 && <li className="p-8 text-center text-sm text-faint">لا سجلات</li>}
        {audit.data?.items.map((r) => (
          <li key={r.id} className="flex items-center gap-3 px-4 py-3 text-sm">
            <Badge tone={r.action === "Insert" ? "green" : "blue"}>{actions[r.action] ?? r.action}</Badge>
            <span className="flex-1 truncate text-muted">{r.changedColumns ?? "—"}</span>
            <span className="text-xs">{r.userName}</span>
            <span className="text-xs text-faint">{formatDateTime(r.timestampUtc)}</span>
          </li>
        ))}
      </ul>
    </Card>
  );
}

function CreditModal({ open, onClose, c }: { open: boolean; onClose: () => void; c: CustomerDetail }) {
  const [form, setForm] = useState({ creditLimit: c.creditLimit, paymentTermDays: c.paymentTermDays, priceListId: c.priceListId ?? "" });
  const lists = useQuery({ queryKey: ["catalog", "price-lists"], queryFn: catalogApi.priceLists, enabled: open });

  useEffect(() => {
    if (open) setForm({ creditLimit: c.creditLimit, paymentTermDays: c.paymentTermDays, priceListId: c.priceListId ?? "" });
  }, [open, c]);

  const save = useAction({
    run: () => customersApi.credit(c.id, { creditLimit: Number(form.creditLimit), paymentTermDays: Number(form.paymentTermDays), priceListId: form.priceListId || null }),
    success: () => ["حُفظت الشروط الائتمانية", "التغيير مسجل في سجل التدقيق."],
    failure: "تعذر الحفظ",
    invalidate: [["crm"]],
    onSuccess: () => { onClose(); },
  });

  const delta = Number(form.creditLimit) - c.creditLimit;
  return (
    <FormModal open={open} onClose={onClose} title="الشروط الائتمانية" submitLabel="حفظ"
      submitting={save.isPending} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <Field label="الحد الائتماني (ريال)" hint={delta !== 0 ? `${delta > 0 ? "رفع" : "خفض"} بمقدار ${money(Math.abs(delta))}` : undefined}>
          <TextInput dir="ltr" type="number" min={0} value={form.creditLimit} onChange={(e) => setForm((f) => ({ ...f, creditLimit: Number(e.target.value) }))} />
        </Field>
        <Field label="أجل السداد (يوم)" hint="0 = نقدي فقط">
          <TextInput dir="ltr" type="number" min={0} max={365} value={form.paymentTermDays} onChange={(e) => setForm((f) => ({ ...f, paymentTermDays: Number(e.target.value) }))} />
        </Field>
        <Field label="قائمة الأسعار">
          <SelectInput value={form.priceListId} onChange={(e) => setForm((f) => ({ ...f, priceListId: e.target.value }))} placeholder="القائمة الافتراضية"
            options={(lists.data ?? []).filter((l) => l.isActive).map((l) => ({ value: l.id, label: l.name }))} />
        </Field>
      </div>
    </FormModal>
  );
}

function SuspendModal({ open, onClose, c }: { open: boolean; onClose: () => void; c: CustomerDetail }) {
  const [reason, setReason] = useState("");
  const save = useAction({
    run: () => customersApi.setStatus(c.id, "Suspended", reason),
    success: () => ["أُوقف العميل", "لا يُحذف أي شيء: يبقى تاريخه كاملاً ويمكن إعادة تفعيله."],
    failure: "تعذر الإيقاف",
    invalidate: [["crm"]],
    onSuccess: () => {
      setReason("");
      onClose();
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title={`إيقاف ${c.name}`} submitLabel="إيقاف العميل"
      submitting={save.isPending} canSubmit={!!reason.trim()} onSubmit={() => save.mutate()} danger>
      <Field label="سبب الإيقاف" required hint="يظهر للمناديب والمشرفين في ملف العميل">
        <TextArea value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: شيك مرتجع، إغلاق المحل مؤقتاً…" />
      </Field>
    </FormModal>
  );
}
