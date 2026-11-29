import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { Building2, Crosshair, MapPin, Phone, Wallet } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal, FormSection } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { toast } from "../../components/ui/toast";
import { LazyMap } from "../../components/map/lazy-map";
import { catalogApi } from "../catalog/catalog-api";
import { customersApi, segmentOf, segments, type CustomerDetail, type CustomerProfileInput, type Segment } from "./customers-api";

const emptyProfile: CustomerProfileInput = { name: "", segment: "Retail", city: "صنعاء" };

/**
 * نموذج العميل (FR-02) بأقسام واضحة: الأساسية ← التواصل ← الموقع والنطاق ← الشروط التجارية.
 * الموقع يُحدد بنقرة على الخريطة أو بموقع الجهاز الحالي (للمستخدم في الميدان).
 * في التعديل لا تظهر الشروط الائتمانية: لها نافذة مستقلة لأن تغييرها حساس ويُدقَّق منفصلاً.
 */
export function CustomerFormModal({ open, onClose, editing, onSaved }: { open: boolean; onClose: () => void; editing?: CustomerDetail | null; onSaved?: (id: string, name: string) => void }) {
  const { user } = useAuth();
  const [profile, setProfile] = useState<CustomerProfileInput>(emptyProfile);
  const [credit, setCredit] = useState({ creditLimit: 0, paymentTermDays: 0, priceListId: "", repId: "" });

  useEffect(() => {
    if (!open) return;
    if (editing) {
      setProfile({
        name: editing.name, legalName: editing.legalName, segment: editing.segment, territoryId: editing.territoryId,
        contactPerson: editing.contactPerson, phone: editing.phone, city: editing.city, address: editing.address,
        latitude: editing.latitude, longitude: editing.longitude, geofenceMeters: editing.geofenceMeters,
        taxNumber: editing.taxNumber, commercialRegister: editing.commercialRegister, notes: editing.notes,
      });
    } else {
      setProfile(emptyProfile);
      setCredit({ creditLimit: 0, paymentTermDays: 0, priceListId: "", repId: "" });
    }
  }, [open, editing]);

  const territories = useQuery({ queryKey: ["crm", "territories"], queryFn: customersApi.territories, enabled: open && can(user, Permissions.organization.read) });
  const priceLists = useQuery({ queryKey: ["catalog", "price-lists"], queryFn: catalogApi.priceLists, enabled: open && !editing && can(user, Permissions.catalog.read) });
  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: open && !editing });

  const set = <K extends keyof CustomerProfileInput>(key: K, value: CustomerProfileInput[K]) => setProfile((p) => ({ ...p, [key]: value }));

  const save = useAction({
    run: async () => {
      const clean: CustomerProfileInput = { ...profile, territoryId: profile.territoryId || null };
      if (editing) {
        await customersApi.update(editing.id, clean);
        return editing.id;
      }
      return customersApi.create({
        profile: clean,
        creditLimit: Number(credit.creditLimit) || 0,
        paymentTermDays: Number(credit.paymentTermDays) || 0,
        priceListId: credit.priceListId || null,
        repId: credit.repId || null,
      });
    },
    success: () => [editing ? "حُفظت بيانات العميل" : "فُتح ملف العميل", editing ? undefined : "حصل على رمز متسلسل من الخادم."],
    failure: "تعذر الحفظ",
    invalidate: [["crm"]],
    onSuccess: (id) => {
      onSaved?.(id, profile.name);
      onClose();
    },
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
    () => (profile.latitude != null && profile.longitude != null
      ? [{ id: "x", lat: profile.latitude, lng: profile.longitude, color: segmentOf(profile.segment).color, title: profile.name || "العميل", radius: profile.geofenceMeters ?? 150 }]
      : []),
    [profile.latitude, profile.longitude, profile.segment, profile.name, profile.geofenceMeters],
  );

  return (
    <FormModal open={open} onClose={onClose} size="lg" title={editing ? `تعديل ${editing.name}` : "فتح ملف عميل جديد"}
      submitLabel="حفظ" submitting={save.isPending} canSubmit={!!profile.name.trim()} onSubmit={() => save.mutate()}>
      <div className="space-y-6">
        <FormSection icon={<Building2 />} title="البيانات الأساسية">
          <Field label="اسم العميل" required><TextInput value={profile.name} onChange={(e) => set("name", e.target.value)} autoFocus /></Field>
          <Field label="الاسم القانوني" hint="كما في السجل التجاري"><TextInput value={profile.legalName ?? ""} onChange={(e) => set("legalName", e.target.value)} /></Field>
          <Field label="الشريحة" required>
            <div className="flex flex-wrap gap-1.5">
              {segments.map((s) => (
                <button key={s.value} type="button" onClick={() => set("segment", s.value as Segment)}
                  className={`rounded-full px-3 py-1.5 text-xs font-semibold ring-1 transition ${profile.segment === s.value ? "text-white ring-transparent" : "text-muted ring-line hover:text-fg"}`}
                  style={profile.segment === s.value ? { background: s.color } : undefined}>
                  {s.label}
                </button>
              ))}
            </div>
          </Field>
          {territories.data && (
            <Field label="المنطقة البيعية">
              <SelectInput value={profile.territoryId ?? ""} onChange={(e) => set("territoryId", e.target.value || null)} placeholder="— بلا منطقة —"
                options={territories.data.items.filter((t) => t.isActive).map((t) => ({ value: t.id, label: `${t.name} (${t.code})` }))} />
            </Field>
          )}
          <Field label="الرقم الضريبي"><TextInput dir="ltr" value={profile.taxNumber ?? ""} onChange={(e) => set("taxNumber", e.target.value)} /></Field>
          <Field label="السجل التجاري"><TextInput dir="ltr" value={profile.commercialRegister ?? ""} onChange={(e) => set("commercialRegister", e.target.value)} /></Field>
        </FormSection>

        <FormSection icon={<Phone />} title="التواصل والعنوان">
          <Field label="الشخص المسؤول"><TextInput value={profile.contactPerson ?? ""} onChange={(e) => set("contactPerson", e.target.value)} /></Field>
          <Field label="الهاتف"><TextInput dir="ltr" inputMode="tel" value={profile.phone ?? ""} onChange={(e) => set("phone", e.target.value)} /></Field>
          <Field label="المدينة"><TextInput value={profile.city ?? ""} onChange={(e) => set("city", e.target.value)} /></Field>
          <Field label="العنوان"><TextInput value={profile.address ?? ""} onChange={(e) => set("address", e.target.value)} /></Field>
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
        </FormSection>

        {!editing && (
          <FormSection icon={<Wallet />} title="الشروط التجارية والإسناد">
            <Field label="الحد الائتماني (ريال)"><TextInput dir="ltr" type="number" min={0} value={credit.creditLimit} onChange={(e) => setCredit((c) => ({ ...c, creditLimit: Number(e.target.value) }))} /></Field>
            <Field label="أجل السداد (يوم)" hint="0 = نقدي"><TextInput dir="ltr" type="number" min={0} max={365} value={credit.paymentTermDays} onChange={(e) => setCredit((c) => ({ ...c, paymentTermDays: Number(e.target.value) }))} /></Field>
            {priceLists.data && (
              <Field label="قائمة الأسعار">
                <SelectInput value={credit.priceListId} onChange={(e) => setCredit((c) => ({ ...c, priceListId: e.target.value }))} placeholder="القائمة الافتراضية"
                  options={priceLists.data.filter((l) => l.isActive).map((l) => ({ value: l.id, label: l.name }))} />
              </Field>
            )}
            {reps.data && reps.data.length > 0 && (
              <Field label="المندوب المسؤول">
                <SelectInput value={credit.repId} onChange={(e) => setCredit((c) => ({ ...c, repId: e.target.value }))} placeholder="— بلا إسناد الآن —"
                  options={reps.data.map((r) => ({ value: r.repId, label: `${r.name} (${r.customers} عميل)` }))} />
              </Field>
            )}
          </FormSection>
        )}

        <Field label="ملاحظات"><TextArea value={profile.notes ?? ""} onChange={(e) => set("notes", e.target.value)} /></Field>
      </div>
    </FormModal>
  );
}

const round = (n: number) => Math.round(n * 1e6) / 1e6;
