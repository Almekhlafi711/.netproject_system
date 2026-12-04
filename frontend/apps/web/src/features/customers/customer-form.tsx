import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { Crosshair, Info, MapPin, Store } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal, FormSection } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { toast } from "../../components/ui/toast";
import { LazyMap } from "../../components/map/lazy-map";
import { customersApi, segmentOf, segments, type CustomerDetail, type FieldProfileInput } from "./customers-api";

const profileOf = (c: CustomerDetail): FieldProfileInput => ({
  segment: c.segment, territoryId: c.territoryId, contactPerson: c.contactPerson,
  latitude: c.latitude, longitude: c.longitude, geofenceMeters: c.geofenceMeters, notes: c.notes,
});

/**
 * الملف الميداني للعميل (FR-02، D3.5): ما تملكه المنصة من العميل ويضبطه مدير المبيعات — الشريحة، والمنطقة البيعية داخل فرعه،
 * والشخص المسؤول، والموقع المؤكد ونطاق قبول الزيارة (BR-11)، والملاحظات. بيانات العميل التجارية (الاسم والهاتف والعنوان
 * والحد الائتماني والأجل وقائمة الأسعار والحالة) من نظام الشركة (ADR-0009) فلا تُحرَّر هنا. الموقع بنقرة على الخريطة أو بموقع
 * الجهاز الحالي (للمستخدم في الميدان).
 */
export function FieldProfileModal({ open, onClose, customer }: { open: boolean; onClose: () => void; customer: CustomerDetail }) {
  const { user } = useAuth();
  const [profile, setProfile] = useState<FieldProfileInput>(() => profileOf(customer));

  useEffect(() => {
    if (open) setProfile(profileOf(customer));
  }, [open, customer]);

  const territories = useQuery({ queryKey: ["crm", "territories"], queryFn: customersApi.territories, enabled: open && can(user, Permissions.organization.read) });
  const set = <K extends keyof FieldProfileInput>(key: K, value: FieldProfileInput[K]) => setProfile((p) => ({ ...p, [key]: value }));

  const halfLocation = (profile.latitude === null) !== (profile.longitude === null);
  const save = useAction({
    run: () => customersApi.fieldProfile(customer.id, {
      ...profile, territoryId: profile.territoryId || null, contactPerson: profile.contactPerson?.trim() || null, notes: profile.notes?.trim() || null,
    }),
    success: "حُفظ الملف الميداني",
    failure: "تعذر الحفظ",
    invalidate: [["crm"]],
    onSuccess: onClose,
  });

  const locate = () => {
    if (!navigator.geolocation) return toast.warning("المتصفح لا يدعم تحديد الموقع");
    navigator.geolocation.getCurrentPosition(
      (pos) => setProfile((p) => ({ ...p, latitude: round(pos.coords.latitude), longitude: round(pos.coords.longitude) })),
      () => toast.warning("تعذر تحديد موقعك", "اسمح للمتصفح بالوصول للموقع، أو انقر على الخريطة."),
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  const point = useMemo(
    () => (profile.latitude !== null && profile.longitude !== null
      ? [{ id: "x", lat: profile.latitude, lng: profile.longitude, color: segmentOf(profile.segment).color, title: customer.name, radius: profile.geofenceMeters ?? 150 }]
      : []),
    [profile.latitude, profile.longitude, profile.segment, profile.geofenceMeters, customer.name],
  );

  return (
    <FormModal open={open} onClose={onClose} size="lg" title={`الملف الميداني: ${customer.name}`}
      submitLabel="حفظ" submitting={save.isPending} canSubmit={!halfLocation} onSubmit={() => save.mutate()}>
      <div className="space-y-6">
        <p className="flex items-start gap-2 rounded-lg bg-surface-alt px-3 py-2 text-xs text-muted">
          <Info className="mt-0.5 size-3.5 shrink-0" />الاسم والهاتف والعنوان والحد الائتماني والأجل وقائمة الأسعار من نظام الشركة، وتصل تغييراتها بالمزامنة.
        </p>

        <FormSection icon={<Store />} title="الشريحة والمنطقة">
          <Field label="الشريحة" required>
            <div className="flex flex-wrap gap-1.5">
              {segments.map((s) => (
                <button key={s.value} type="button" onClick={() => set("segment", s.value)} aria-pressed={profile.segment === s.value}
                  className={`rounded-full px-3 py-1.5 text-xs font-semibold ring-1 transition ${profile.segment === s.value ? "text-white ring-transparent" : "text-muted ring-line hover:text-fg"}`}
                  style={profile.segment === s.value ? { background: s.color } : undefined}>
                  {s.label}
                </button>
              ))}
            </div>
          </Field>
          {territories.data && (
            <Field label="المنطقة البيعية" hint={customer.branchName ? `مناطق فرع ${customer.branchName}` : undefined}>
              <SelectInput value={profile.territoryId ?? ""} onChange={(e) => set("territoryId", e.target.value || null)} placeholder="— بلا منطقة —"
                options={territories.data.items.filter((t) => t.isActive && t.branchId === customer.branchId).map((t) => ({ value: t.id, label: `${t.name} (${t.code})` }))} />
            </Field>
          )}
          <Field label="الشخص المسؤول"><TextInput value={profile.contactPerson ?? ""} onChange={(e) => set("contactPerson", e.target.value)} maxLength={120} /></Field>
        </FormSection>

        <FormSection icon={<MapPin />} title="الموقع والنطاق الجغرافي" columns={3}
          hint="انقر على الخريطة لتحديد موقع المحل. الدائرة المتقطعة هي النطاق الذي تُقبل فيه زيارة المندوب (BR-11)."
          action={<Button size="sm" icon={<Crosshair className="size-3.5" />} onClick={locate}>موقعي الحالي</Button>}>
          <div className="sm:col-span-full">
            <LazyMap height={240} points={point} onPick={(lat, lng) => setProfile((p) => ({ ...p, latitude: round(lat), longitude: round(lng) }))} />
          </div>
          <Field label="خط العرض"><TextInput dir="ltr" type="number" step="0.000001" value={profile.latitude ?? ""} onChange={(e) => set("latitude", e.target.value === "" ? null : Number(e.target.value))} /></Field>
          <Field label="خط الطول"><TextInput dir="ltr" type="number" step="0.000001" value={profile.longitude ?? ""} onChange={(e) => set("longitude", e.target.value === "" ? null : Number(e.target.value))} /></Field>
          <Field label="نصف قطر النطاق (متر)" hint="فارغ = السياسة العامة"><TextInput dir="ltr" type="number" min={20} max={2000} value={profile.geofenceMeters ?? ""} onChange={(e) => set("geofenceMeters", e.target.value === "" ? null : Number(e.target.value))} /></Field>
          {halfLocation && <p role="alert" className="text-xs font-semibold text-danger sm:col-span-full">أدخل خطي العرض والطول معاً، أو امسحهما معاً.</p>}
        </FormSection>

        <Field label="ملاحظات"><TextArea value={profile.notes ?? ""} onChange={(e) => set("notes", e.target.value)} maxLength={1000} /></Field>
      </div>
    </FormModal>
  );
}

const round = (n: number) => Math.round(n * 1e6) / 1e6;
